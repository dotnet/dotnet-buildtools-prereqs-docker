# Signing keys

The Dockerfiles in this repository download sources and packages and check their
signatures. A signature check is only as trustworthy as the key it is checked against,
so the keys are checked in to this repository and are never downloaded during a build.

> Software supply chain attacks make for a bad day; builds broken by failed checksums do not.

## Why keys are checked in

A key that is fetched during the build is chosen by whoever controls the download at
that moment. Someone who can replace the archive can usually replace the key served
next to it, and the signature check then passes against their key. Fetching the key
adds no security over not checking the signature at all.

A checked-in key is a pin. The build trusts exactly the key that was reviewed, and
changing that trust requires a pull request.

### Why not download the key and check its hash in the Dockerfile

A Dockerfile could download the key and compare it with a SHA-256 value written in
the Dockerfile. That is also a pin, and the security of the two patterns is the same:
either way, the build trusts only the key that was reviewed.

The difference is the workflow around the pin. Checked-in key files are easier to
audit, and pull request review is part of that audit:

- **A hard boundary.** A key changes only when a file in a `signing-keys/` directory
  changes. Those directories have their own code owners and their own checks, so a
  change of trust is a visible event in review and cannot pass as one edited line
  among many in a Dockerfile.
- **An inventory.** The keys this repository trusts are the `.asc` files in it. A
  supply chain audit lists them with one file search. Hashes and URLs spread across
  Dockerfiles have to be found, downloaded and matched up first.

It is also simpler. Every key is handled the same way, and a Dockerfile only copies a
key and uses it.

## The build fails when a key changes

When an upstream project rotates its key or changes its release signer, signature
verification fails and the image stops building. This is intended. Some keys rotate
on a schedule (Kitware replaces its APT key annually), so expect it.

Do not replace a key just to make the build pass. If upstream has not confirmed a
key rotation, renewal, or signer change, investigate the failure as a possible
compromise before replacing the key.

Start with the **first error** in the build log.

| First error | What to do |
| --- | --- |
| Staging reports a missing key, missing hash file, or a key that does not match its hash file | Check the path and diff for the named key and its hash file. Restore the reviewed files for an accidental edit. For an intentional update, confirm the key as described below before regenerating the hash file. |
| A downloaded archive or detached signature fails its pinned SHA-256 check, or GPG reports a bad signature | Check that the archive and signature are the exact pair published for the pinned release. Investigate changed or damaged downloads before editing a trust anchor. |
| GPG reports a missing public key, or APT reports a missing or expired key | Identify the release or feed in the failing Dockerfile. Check the upstream policy linked in [Keys in this repository](#keys-in-this-repository) for a signer change, renewal, or rotation. |

For a confirmed key update:

1. Establish the expected **full primary fingerprint** from the upstream project or
   signer announcement, independently of the key download. If you cannot establish
   which key should sign the release, stop and investigate.
2. Download the candidate key from the **Download** link in [Keys in this repository](#keys-in-this-repository).
   For a new signer on the Ubuntu keyserver, replace the fingerprint in the lookup
   URL with the confirmed new fingerprint. Inspect the download with
   `gpg --show-keys --with-fingerprint candidate.asc` and compare the full fingerprint.
   For LLVM, extract the individual signer from the bundle as shown below.
3. Verify the artifact that failed. For a detached signature, use the candidate key
   in a temporary directory and run the same verification as the Dockerfile:

   ```sh
   gpg --dearmor --output candidate.gpg candidate.asc
   gpgv --keyring ./candidate.gpg archive.tar.xz.sig archive.tar.xz
   ```

   Substitute the actual filenames. The FreeBSD images use the same key for both
   libmd and libbsd, so verify both pinned releases. For APT keys, the consuming
   image's `apt-get update` checks the signed metadata for its configured feed.
4. Update the key in each lifecycle directory that uses the new signer, or in
   `eng/signing-keys/` for a shared key. Regenerate its [hash file](#hash-files),
   update the list of keys, and link the upstream confirmation in the PR. Key changes
   trigger the full image PR build. Check that the consuming image builds pass.

## Expired keys

An expired key in this repository is not a problem by itself. Do not replace a key
because it has expired, and do not treat an expired key as a sign of compromise.

An expiry date is a note that the owner puts on their own key and can change at any
time. It does not change whether a signature is genuine. Owners often extend the
date and do not republish the key everywhere, so the copy that a project publishes
can show an old date. The LLVM key for Tom Stellard is an example: the copy in
LLVM's key bundle expired in May 2025, and LLVM releases signed after that date
verify against it.

What happens depends on how the key is used:

| Use | Keys | When the key expires |
| --- | --- | --- |
| Checking a downloaded file with `gpgv` or `gpg` | LLVM, libbsd, Ubuntu keyring | Nothing. `gpgv` does not check the expiry date, and `gpg` prints a warning. The build passes. |
| Checking an APT repository | Microsoft, Kitware | `apt-get update` fails. Follow the steps in [The build fails when a key changes](#the-build-fails-when-a-key-changes). |

Accepting an expired key for a downloaded file is safe because the Dockerfile
pins the release and the key. An expiry date does not protect against a stolen key,
because whoever holds the private key can extend the date. The protection is that
the key is checked in and that a change to it is reviewed.

Replace a key only when the build fails or when upstream announces a new key.

## Where keys live

| Location | Use for |
| --- | --- |
| `signing-keys/` in a lifecycle directory, such as `src/azurelinux/4.0/net12.0/signing-keys/` or `src/ubuntu/22.04/signing-keys/` | Keys used by the images in that directory. This is the default. |
| `eng/signing-keys/` | Keys that are not tied to a lifecycle and are used across distros or versions, such as the Microsoft package repository key. |

A lifecycle directory is the one that is deleted as a unit when it goes out of support:
the .NET version directory for Azure Linux, and the OS version directory for Ubuntu.
Keeping keys there makes it clear which key a Dockerfile uses and removes the keys
with the directory. The same key can therefore appear in more than one directory.

Lifecycle directories are preferred. Reviewers should not approve a pull request that
adds a key to `eng/signing-keys/` unless it gives a strong reason that the key is
global. A key is global when it is expected to outlive every lifecycle directory and
is used across distros, and the Microsoft signing keys are the clear example. A key
that is shared by a few directories today is not global for that reason alone; copy it
into each lifecycle directory instead.

```text
eng/signing-keys/
    microsoft.asc
    microsoft.asc.sha256
src/azurelinux/4.0/net12.0/
    signing-keys/
        llvm-release-key.asc
        llvm-release-key.asc.sha256
        dimitri_john_ledkov.asc
        dimitri_john_ledkov.asc.sha256
    crossdeps-builder/amd64/Dockerfile
    opt/Dockerfile
```

## Keys in this repository

Each entry links to the key and to the upstream policy for it, where one is published.
"Copies" is how many files to expect; a key that lives in lifecycle directories has one
copy per directory that uses it, and only one example is linked.

- **Microsoft package repositories** — [`eng/signing-keys/microsoft.asc`](./microsoft.asc)
  - Download: [microsoft.asc](https://packages.microsoft.com/keys/microsoft.asc) or [microsoft-2025.asc](https://packages.microsoft.com/keys/microsoft-2025.asc), according to the feed policy below.
  - Fingerprint: `BC52 8686 B50D 79E3 39D3 721C EB3E 94AD BE12 29CF`
  - Copies: one, shared by all images.
  - Policy: [Linux package repository for Microsoft software](https://learn.microsoft.com/en-us/linux/packages)
    publishes the fingerprint. This key signs repositories created before May 2025
    (up to Ubuntu 25.04, Debian 12, RHEL 9). Repositories created later are signed
    with `microsoft-2025.asc`, which must be added here as a second key before an
    image uses one of them.
- **LLVM releases** — [`src/azurelinux/3.0/net11.0/signing-keys/llvm-release-key.asc`](../../src/azurelinux/3.0/net11.0/signing-keys/llvm-release-key.asc)
  - Download: [LLVM release key bundle](https://releases.llvm.org/release-keys.asc). See [Extracting an LLVM signer](#extracting-an-llvm-signer).
  - Fingerprints: `474E 2231 6ABF 4785 A88C 6E8E A2C7 94A9 8641 9D8A` (Tom Stellard;
    Azure Linux 3.0 `net8.0` and `net10.0`),
    `FFB3 3689 80F3 E6BB 5737 145A 316C 56D0 64CA CBA5` (Douglas Yung; Azure Linux 3.0
    and 4.0 `net11.0`), `D574 BD5D 1D0E 9889 5E3B F900 44F2 485E 45D5 9042`
    (Tobias Hieta; Azure Linux 4.0 `net12.0`).
  - Copies: one per .NET version directory that builds LLVM. The copies are not all
    the same key, because each holds only the key of the release manager who signed
    the LLVM version that directory builds.
  - Policy: [How To Release LLVM To The Public](https://llvm.org/docs/HowToReleaseLLVM.html)
    states that the release manager signs the tarballs. Release managers change
    between and sometimes within release series, so expect a different key when the
    LLVM version is updated. The keys are published in
    [`release-keys.asc`](https://releases.llvm.org/release-keys.asc);
    a new signer is announced on LLVM Discourse, as
    [Douglas Yung was](https://discourse.llvm.org/t/release-managers-for-the-upcoming-21-1-3-and-21-1-4/88316).
- **libbsd and libmd releases** — [`src/azurelinux/3.0/net11.0/signing-keys/libbsd-release-key.asc`](../../src/azurelinux/3.0/net11.0/signing-keys/libbsd-release-key.asc)
  - Download: [libbsd maintainer key from the Ubuntu keyserver](https://keyserver.ubuntu.com/pks/lookup?op=get&search=0x4F3E74F436050C10F5696574B972BF3EA4AE57A3).
  - Fingerprint: `4F3E 74F4 3605 0C10 F569 6574 B972 BF3E A4AE 57A3`
  - Copies: one, in the only directory that builds the FreeBSD cross images.
  - Policy: the [libbsd website](https://libbsd.freedesktop.org/wiki/) states that
    releases are signed by the current maintainer and publishes the fingerprint.
- **Ubuntu keyring checksums** — [`src/azurelinux/3.0/net11.0/signing-keys/dimitri_john_ledkov.asc`](../../src/azurelinux/3.0/net11.0/signing-keys/dimitri_john_ledkov.asc)
  - Download: [Dimitri John Ledkov's key from the Ubuntu keyserver](https://keyserver.ubuntu.com/pks/lookup?op=get&search=0x10613B9B21177FF0378081BABD8205930270C1A5).
  - Fingerprint: `1061 3B9B 2117 7FF0 3780 81BA BD82 0593 0270 C1A5`
  - Copies: one per .NET version directory that has a `crossdeps-builder` image. All copies
    hold the same key.
  - Policy: none is published. The key belongs to the Ubuntu developer who signed the
    `SHA512SUMS.txt.asc` of the pinned `ubuntu-keyring` package, so it changes only
    when that package version is updated.
- **Kitware APT repository** — [`src/ubuntu/22.04/signing-keys/kitware-archive-key.asc`](../../src/ubuntu/22.04/signing-keys/kitware-archive-key.asc)
  - Download: [current Kitware archive key](https://apt.kitware.com/keys/kitware-archive-latest.asc).
  - Fingerprint: `4DBE BE3E EC96 E7B8 C6EC 5BE9 9E92 FDC6 C5B9 BA75`
  - Copies: one.
  - Policy: the [Kitware APT repository](https://apt.kitware.com/) page publishes the
    current fingerprint. Kitware replaces the key annually.

Update this list when a key is added, removed or replaced.

### Extracting an LLVM signer

In a temporary working directory, set `fingerprint` to the independently confirmed
full primary fingerprint for the pinned LLVM release. Import the upstream bundle
into a fresh keyring and export only that signer. `export-minimal` leaves out
signatures that other people have made on the key, which keeps the file small:

```sh
curl -fsSLo release-keys.asc https://releases.llvm.org/release-keys.asc
mkdir -m 700 gnupg
gpg --homedir ./gnupg --batch --import release-keys.asc
gpg --homedir ./gnupg --armor --export-options export-minimal --export "$fingerprint" > candidate.asc
gpg --show-keys --with-fingerprint candidate.asc
```

Confirm the output lists exactly the expected primary key before verifying the tarball.

## Hash files

Every `<key>.asc` has a `<key>.asc.sha256` file next to it, in the format that
`sha256sum` writes:

```console
$ cd src/azurelinux/4.0/net12.0/signing-keys
$ sha256sum llvm-release-key.asc > llvm-release-key.asc.sha256
$ sha256sum -c llvm-release-key.asc.sha256
llvm-release-key.asc: OK
```

The hash file records which exact key file was reviewed. It catches an accidental or
unreviewed edit to a key, and it makes a key change show up as a readable one-line
diff, which the `.asc` diff is not. To compare a key with what upstream publishes, use
the fingerprints in the list above (`gpg --show-keys <key>.asc` prints the fingerprint).

## Using a key in a Dockerfile

Reference the key as `.signing-keys/<key>.asc`. To verify a detached signature, use an
explicit keyring and name both the signature and the signed file:

```dockerfile
COPY .signing-keys/example.asc ./signing-key.asc
RUN gpg --batch --dearmor --output signing-key.gpg signing-key.asc && \
    gpgv --keyring ./signing-key.gpg archive.tar.xz.sig archive.tar.xz
```

A Docker build can only read files in its build context, which is the Dockerfile's
directory. `eng/Stage-EngCommon.ps1` copies each referenced key into a `.signing-keys/`
directory in that context. For each key it uses the nearest `signing-keys/` directory
at or above the Dockerfile that has the key, and otherwise `eng/signing-keys/`. It
fails if a key is not found or does not match its hash file.

`build.ps1` and the image pipelines run the staging script. For a direct `docker build`,
run `pwsh ./eng/Stage-EngCommon.ps1` first and `pwsh ./eng/Stage-EngCommon.ps1 -Clean`
afterward. The `.signing-keys/` directories are ignored by git; edit the keys in
`signing-keys/` instead.

## Validation

Keys are checked in two places:

- Every Linux image build, in pull request, official and scheduled pipeline runs and
  in `build.ps1`, runs `eng/Stage-EngCommon.ps1` before it builds anything. The script
  checks every key that any Dockerfile references against its hash file. The pipelines
  do not run it for Windows images, which do not use signing keys.
- Every pull request runs the tests in `SigningKeyTests`.

The staging script checks all referenced keys, not only the keys of the images being
built. A key that does not match its hash file therefore fails every image build in
the repository: a bad key in an Ubuntu directory stops the Azure Linux images from
building, and the reverse. This is intended. A key that does not match its hash file
means that a trust anchor was changed without review or by accident, and that is a
reason to stop all builds until someone has looked at it. The cost is small, because
the check takes milliseconds and the fix is a one-line change once the key is confirmed.

This applies only to a key that disagrees with its hash file. When an upstream project
rotates its key, only the images that verify against that key fail, as described in
[The build fails when a key changes](#the-build-fails-when-a-key-changes).

The tests in `SigningKeyTests` check that:

- every key is in a `signing-keys/` directory
- every key has a hash file that matches it, and every hash file has a key
- no Dockerfile downloads a key, whether with `curl` or `wget`, from a keyserver, with
  `gpg --recv-keys` or `gpg --fetch-keys`, or with `rpm --import` of a URL

### When a key change is built

A build normally rebuilds an image only when its Dockerfile or its base image has
changed. A key is neither, so the pipelines check for key changes themselves: a build
whose commit changes a key or a hash file builds all images.

- A pull request that changes a key is tested against every image before it merges.
- After the merge, the official pipeline rebuilds and publishes all images with the
  new key.

The check compares the commit being built with its first parent. A squash merge or a
merge commit always satisfies this. With a rebase merge, the key change is detected
only if it is in the last commit. If it is missed, queue the official pipeline with
`noCache` set to `true`, or wait for the next scheduled build, which rebuilds
everything.

### Running the tests

To run only the signing key tests:

```console
pwsh ./run-tests.ps1 -OptionalArgs '--filter-class','*SigningKeyTests'
```

The tests confirm that a key and its hash file agree. They cannot confirm that the key
is the right one; that is what the review of a key change is for. `CODEOWNERS`
requests reviewers for key changes, and requiring their approval depends on branch
protection.
