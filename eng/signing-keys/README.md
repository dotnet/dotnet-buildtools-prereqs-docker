# Signing keys

The Dockerfiles in this repository download sources and packages and check their
signatures. A signature check is only as trustworthy as the key it is checked against,
so the keys are checked in to this repository and are never downloaded during a build.

## Why keys are checked in

A key that is fetched during the build is chosen by whoever controls the download at
that moment. Someone who can replace the archive can usually replace the key served
next to it, and the signature check then passes against their key. Fetching the key
adds no security over not checking the signature at all.

A checked-in key is a pin. The build trusts exactly the key that was reviewed, and
changing that trust requires a pull request.

## The build fails when a key changes

When an upstream project rotates its key or changes its release signer, signature
verification fails and the image stops building. This is intended. Some keys rotate
on a schedule (Kitware replaces its APT key annually), so expect it.

When verification fails:

1. Do not replace the key just to make the build pass.
2. Find the upstream announcement of the rotation or the new signer.
3. Obtain the new key and confirm its fingerprint against a source that is
   independent of the download, such as the announcement or the project's website.
4. Update the `.asc` file and its `.asc.fingerprint` file in the same pull request and
   link the announcement.

If there is no announcement, treat the failure as a possible compromise of the
download and investigate before changing anything.

## Where keys live

| Location | Use for |
| --- | --- |
| Root of a version directory, such as `src/azurelinux/3.0/net11.0/` | Keys used by the images of that version. This is the default. |
| `eng/signing-keys/` | Keys that are not tied to a version and are used across distros or versions, such as the Microsoft package repository key. |

Keeping a key in the version directory makes it clear which key a Dockerfile uses and
removes the key when the version directory is deleted. The same key can therefore
appear in more than one version directory.

## Keys in this repository

Each entry links to the key and to the upstream policy for it, where one is published.
"Copies" is how many files to expect; a key that lives in version directories has one
copy per version that uses it, and only one example is linked.

- **Microsoft package repositories** — [`eng/signing-keys/microsoft.asc`](./microsoft.asc)
  - Fingerprint: `BC52 8686 B50D 79E3 39D3 721C EB3E 94AD BE12 29CF`
  - Copies: one, shared by all images.
  - Policy: [Linux package repository for Microsoft software](https://learn.microsoft.com/en-us/linux/packages)
    publishes the fingerprint. This key signs repositories created before May 2025
    (up to Ubuntu 25.04, Debian 12, RHEL 9). Repositories created later are signed
    with `microsoft-2025.asc`, which must be added here as a second key before an
    image uses one of them.
- **LLVM releases** — [`src/azurelinux/3.0/net11.0/llvm-release-key.asc`](../../src/azurelinux/3.0/net11.0/llvm-release-key.asc)
  - Fingerprint: differs by version directory; see each `llvm-release-key.asc.fingerprint`.
  - Copies: one per version directory that builds LLVM. The copies are not all the
    same key, because each holds only the key of the release manager who signed the
    LLVM version that directory builds.
  - Policy: [How To Release LLVM To The Public](https://llvm.org/docs/HowToReleaseLLVM.html)
    states that the release manager signs the tarballs. Release managers change
    between and sometimes within release series, so expect a different key when the
    LLVM version is updated. Most keys are published in
    [`release-keys.asc`](https://github.com/llvm/www-releases/blob/main/release-keys.asc);
    a new signer is announced on [LLVM Discourse](https://discourse.llvm.org/).
- **libbsd and libmd releases** — [`src/azurelinux/3.0/net11.0/libbsd-release-key.asc`](../../src/azurelinux/3.0/net11.0/libbsd-release-key.asc)
  - Fingerprint: `4F3E 74F4 3605 0C10 F569 6574 B972 BF3E A4AE 57A3`
  - Copies: one, in the only version directory that builds the FreeBSD cross images.
  - Policy: the [libbsd website](https://libbsd.freedesktop.org/wiki/) states that
    releases are signed by the current maintainer and publishes the fingerprint.
- **Ubuntu keyring checksums** — [`src/azurelinux/3.0/net11.0/dimitri_john_ledkov.asc`](../../src/azurelinux/3.0/net11.0/dimitri_john_ledkov.asc)
  - Fingerprint: `1061 3B9B 2117 7FF0 3780 81BA BD82 0593 0270 C1A5`
  - Copies: one per version directory that has a `crossdeps-builder` image. All copies
    hold the same key.
  - Policy: none is published. The key belongs to the Ubuntu developer who signed the
    `SHA512SUMS.txt.asc` of the pinned `ubuntu-keyring` package, so it changes only
    when that package version is updated.
- **Kitware APT repository** — [`src/ubuntu/22.04/kitware-archive-key.asc`](../../src/ubuntu/22.04/kitware-archive-key.asc)
  - Fingerprint: `4DBE BE3E EC96 E7B8 C6EC 5BE9 9E92 FDC6 C5B9 BA75`
  - Copies: one.
  - Policy: the [Kitware APT repository](https://apt.kitware.com/) page publishes the
    current fingerprint. Kitware replaces the key annually.

Update this list when a key is added, removed or replaced.

## Fingerprint files

Every `<key>.asc` has a `<key>.asc.fingerprint` file next to it. It lists the
fingerprint of each primary key in the `.asc` file, one per line. Lines that start
with `#` are comments, and name the signer and where the key was obtained:

```text
# LLVM release signing key: Tom Stellard
# Source: https://github.com/llvm/www-releases/blob/main/release-keys.asc
474E22316ABF4785A88C6E8EA2C794A986419D8A
```

The fingerprint is the value that upstream projects publish, so a reviewer can compare
it with the upstream source without any tools. It also makes a key change show up as a
one-line diff that is readable, which the `.asc` diff is not.

## Using a key in a Dockerfile

Reference the key as `signing-keys/<key>.asc`. To verify a detached signature, use an
explicit keyring and name both the signature and the signed file:

```dockerfile
COPY signing-keys/example.asc ./signing-key.asc
RUN gpg --batch --dearmor --output signing-key.gpg signing-key.asc && \
    gpgv --keyring ./signing-key.gpg archive.tar.xz.sig archive.tar.xz
```

A Docker build can only read files in its build context, which is the Dockerfile's
directory. `eng/Stage-EngCommon.ps1` copies each referenced key into a `signing-keys/`
directory in that context. For each key it uses the nearest file with that name in the
Dockerfile's directory or a parent directory below `src/`, and otherwise the file in
`eng/signing-keys/`. It fails if the key is not found.

`build.ps1` and the image pipelines run the staging script. For a direct `docker build`,
run `pwsh ./eng/Stage-EngCommon.ps1` first and `pwsh ./eng/Stage-EngCommon.ps1 -Clean`
afterward. The staged copies are ignored by git; edit the canonical keys instead.

## Validation

The tests in `SigningKeyTests` run on every pull request and check that:

- every key has a fingerprint file, and every fingerprint file has a key
- each key file contains exactly the primary keys listed in its fingerprint file
- no Dockerfile downloads a key

To run only these tests:

```console
pwsh ./run-tests.ps1 -OptionalArgs '--filter-class','*SigningKeyTests'
```

The tests confirm that a key and its fingerprint file agree. They cannot confirm that
the key is the right one; that is what the review of a key change is for. `CODEOWNERS`
requests reviewers for key changes, and requiring their approval depends on branch
protection.
