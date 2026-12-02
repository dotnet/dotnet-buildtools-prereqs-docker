# Dockerfiles for Building and Testing the .NET Product

The Dockerfiles in this repository are used for building and testing the .NET product. They are intended for the use of the .NET engineering team and not supported. Feel free to use or contribute to these Dockerfiles if they are useful to you.

The Dockerfiles establish build and test environments for supported Linux and Windows distributions. Teams reference these images from their build and test pipelines.

The images are provided and removed according to [Prereq container image lifecycle](./lifecycle.md).

For any questions, please feel free to open an [issue](https://github.com/dotnet/dotnet-buildtools-prereqs-docker/issues) and mention [@dotnet/dotnet-docker-reviewers](https://github.com/orgs/dotnet/teams/dotnet-docker-reviewers).

## Where are the published images

The images produced from the Dockerfiles in this repository are published to the `mcr.microsoft.com/dotnet-buildtools/prereqs` container repository.

- [Latest tags](https://github.com/dotnet/versions/blob/main/build-info/docker/image-info.dotnet-dotnet-buildtools-prereqs-docker-main.json)
- [Full list of tags](https://mcr.microsoft.com/v2/dotnet-buildtools/prereqs/tags/list)

## How to identify an image

There are two tag formats used by the images from this repository. Most of the images follow the format `mcr.microsoft.com/dotnet-buildtools/prereqs:<os-name>-<os-version>-<variant>-<architecture>`.

- `<os-name>` - Name of the Linux distribution or Windows OS the image is based on
- `<os-version>` - Version of the OS
- `<variant>` - Name describing the specialization purpose of the image.
Often special dependencies are needed for certain parts of the product.
It can be beneficial to separate these dependencies into a separate Dockerfile/image.
- `<architecture>` - Architecture of the OS.

Examples:

- mcr.microsoft.com/dotnet-buildtools/prereqs:alpine-3.20-amd64
- mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-helix-arm64v8

The cross-compilation images follow the format `mcr.microsoft.com/dotnet-buildtools/prereqs:<os-name>-<os-version>-<variant>-cross-<target>`. These are all implicitly amd64 images.

- `<target>` - Specifies the target for cross-compilation, including the targeted architecture and libc variant (glibc if not specified, or musl).

Examples:

- mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-net8.0-cross-arm64
- mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-net10.0-cross-amd64-musl

## How to modify or create a new image

There will be a need for modifying existing Dockerfiles or creating new ones.
For example, when a new Linux distribution/version needs to be supported, a corresponding Dockerfile will need to be created.
The following steps are a guideline for modifying/creating Dockerfiles.

### Source signature verification

Keep signing keys in the repository as trust anchors, not downloaded by Dockerfiles or
build scripts. Store shared keys in `eng/signing-keys/` and document each key's
fingerprint and source or signer announcement next to its entry in `CODEOWNERS`.
Key changes must be deliberate and reviewed, for example following an announced
rotation or a new release signer; do not replace a key just because verification fails.
Investigate the failure and link the relevant announcement when changing a key.
CODEOWNERS requests reviewers; requiring their approval also depends on branch protection.

Copy the key into the build and verify detached signatures against an explicit
keyring and both filenames, for example:

```dockerfile
COPY signing-keys/example.asc ./signing-key.asc
RUN gpg --batch --dearmor --output signing-key.gpg signing-key.asc && \
    gpgv --keyring ./signing-key.gpg archive.tar.xz.sig archive.tar.xz
```

`build.ps1` and the image pipelines stage `eng/signing-keys/` in Dockerfile
build contexts that use `COPY signing-keys/`. For direct Docker builds, run
`pwsh ./eng/Stage-EngCommon.ps1` first and `pwsh ./eng/Stage-EngCommon.ps1 -Clean`
afterward. The staged copies are build artifacts; edit the canonical keys instead.

### Dockerfile changes

1. Edit Dockerfiles
    - Add/Update the Dockerfile(s)
    - If new Dockerfile(s) were added:
        - Place each Dockerfile in the [appropriate src folder](#source-folder-structure)
        - Update the [manifest](#manifest)
        - Update the [CODEOWNERS](./CODEOWNERS) with the respective team code owner(s) (not individual users) for the Dockerfile(s) and list `@dotnet/dotnet-docker-reviewers` as a secondary owner.
        Team code owners must be assigned to each Dockerfile.
        To learn about the expectations of the code owners, see the [Code Owner Responsibilities](#code-owner-responsibilities).

2. Validate the changes locally by running [build.ps1](./build.ps1).
It is strongly suggested to specify the `-Paths` option to avoid the overhead of building all the images.

    For example, if editing the [Fedora 40 Dockerfile](./src/fedora/40/amd64/Dockerfile), then run the following command to build just that Dockerfile.

    ```powershell
    .\build.ps1 -Paths "*fedora/40/amd64*"
    ```

    It is a good practice to use `--dry-run` option on the first attempt to verify what commands will get run.

    ```powershell
    .\build.ps1 -Paths "*fedora/40/amd64*" -OptionalImageBuilderArgs "--dry-run"
    ```

    Partial paths and wildcards in the `-Paths` option are also supported.  The following example will build all the Fedora Dockerfiles.

    ```powershell
    .\build.ps1 -Paths "*fedora/*"
    ```

    To build a dependency graph when there are dependent images, multiple paths can be specified.

    ```powershell
    .\build.ps1 -Paths "*alpine/3.20/amd64*","*alpine/3.20/withnode/amd64*"
    ```

     Alternatively, wildcards can by utilized to specify everything under a shared directory.
     Using wildcards can sometimes cause extra images to be built outside of the dependency graph which may be undersirable.
     In this case, it is recommended to utilize the multiple `paths` approach.

    ```powershell
    .\build.ps1 -Paths "*alpine/3.20*"
    ```

3. Prepare a PR

## When do images get built

The images from this repository get built and published whenever one of the following occurs:

- The corresponding Dockerfile is modified.
- The base image is updated (a new version of the image referred to by the [`FROM`](https://docs.docker.com/engine/reference/builder/#from) statement).
- According to the schedule defined in the [pipeline yaml](eng/pipelines/dotnet-buildtools-prereqs-official.yml).

## How to identify the image digest

The images from this repo are being [rebuilt continuously](#when-do-images-get-built).
As such, in order to diagnose issues/regressions, it is sometimes necessary to be able to identity the specific image used in CI/Helix test runs.
This is useful when needing to examine a previously working version of the image.
The image tag will always reference the latest image version.
To examine an older image, you'll need to retrieve it via its digest which uniquely identifies that specific version of the image.
To retrieve the digest, identify the logic that pulls the image and inspect the output.
For example, to find the image digest of a containerized AzDO job, look at the output of the `Initialize containers` step.

```bash
...
/usr/bin/docker pull mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-net11.0-build-amd64
azurelinux-3.0-net11.0-build-amd64: Pulling from dotnet-buildtools/prereqs
6bb2b594c3c6: Pull complete
364a0c9b36d5: Pull complete
4db1ccf8e98b: Pull complete
Digest: sha256:65adf9bd14c9e8411aa3617cd90c99b64527677c0beec839b80bc1e144a2c72f
Status: Downloaded newer image for mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-net11.0-build-amd64
mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-net11.0-build-amd64
...
```

In this case the digest of the `mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-net11.0-build-amd64` image at the time of this build run is `sha256:65adf9bd14c9e8411aa3617cd90c99b64527677c0beec839b80bc1e144a2c72f`.
You can pull this image by its digest via `docker pull mcr.microsoft.com/dotnet-buildtools/prereqs@sha256:65adf9bd14c9e8411aa3617cd90c99b64527677c0beec839b80bc1e144a2c72f`.

### How to identity the Dockerfile an image was built from

The Dockerfile that an image was built from can be found given the [image digest](#how-to-identify-the-image-digest).
This is possible by searching [version info](https://github.com/dotnet/versions/blob/main/build-info/docker/image-info.dotnet-dotnet-buildtools-prereqs-docker-main.json) for this repository.

```bash
$ git log -S"mcr.microsoft.com/dotnet-buildtools/prereqs@sha256:65adf9bd14c9e8411aa3617cd90c99b64527677c0beec839b80bc1e144a2c72f" -- .\build-info\docker\image-info.dotnet-dotnet-buildtools-prereqs-docker-main.json
commit d72c479822817c415e180e6171a413caad930413
Author: dotnet-docker-bot <dotnet-docker-bot@microsoft.com>
Date:   Tue Mar 10 21:45:47 2026 +0000

    Merging Docker image info updates from build
```

From this commit of the `image-info.dotnet-dotnet-buildtools-prereqs-docker-main.json`, you can retrieve the Dockerfile's `commitUrl`.

``` json
{
  "dockerfile": "src/azurelinux/3.0/net11.0/build/amd64/Dockerfile",
  "simpleTags": [
    "azurelinux-3.0-net11.0-build-amd64"
  ],
  "digest": "mcr.microsoft.com/dotnet-buildtools/prereqs@sha256:65adf9bd14c9e8411aa3617cd90c99b64527677c0beec839b80bc1e144a2c72f",
  "baseImageDigest": "mcr.microsoft.com/dotnet/runtime-deps@sha256:e444e14ff43039ef0bfdd99e45914187fdbc61f23b6c6eaea488ad2cc99d53f0",
  "osType": "Linux",
  "osVersion": "azurelinux3.0",
  "architecture": "amd64",
  "created": "2026-03-10T20:26:41.9577696Z",
  "commitUrl": "https://github.com/dotnet/dotnet-buildtools-prereqs-docker/blob/bb84b157841c4df1d27afbac42a3ddc896649106/src/azurelinux/3.0/net11.0/build/amd64/Dockerfile",
  "layers": [
    {
      "digest": "sha256:6bb2b594c3c67efca32a199afa9fef91057a9d655039b8c89e7a4598cb0572fc",
      "size": 249076366
    },
    {
      "digest": "sha256:4db1ccf8e98bd29db5facba640134f0a3aeeaeff565a029c640e14f3af57efc9",
      "size": 748187
    },
    {
      "digest": "sha256:364a0c9b36d5576e4c41b93a114e80b9ed1dccd5f51ecf3b5abce305835fae87",
      "size": 18191845
    },
    {
      "digest": "sha256:22bac6e7d2dcb0365754de2cc651c153d2ecb6a9d7aeaabb3f107163638d4968",
      "size": 31717213
    }
  ]
}
```

## Additional Info

### Source Folder Structure

The folder structure used in [src](./src) aligns with the tagging convention - `<os-name>-<os-version>-<variant>-<architecture>` or `<os-name>-<os-version>-<variant>-cross-<target>`.
For example, the Dockerfile used to produce the `mcr.microsoft.com/dotnet-buildtools/prereqs:alpine-3.23-amd64` image is stored in the [src/alpine/3.23/amd64](./src/alpine/3.20/amd64) folder.
The Dockerfile used to produce the `mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-net8.0-cross-arm64` image is stored in the [src/azurelinux/3.0/net8.0/cross/arm64](./src/azurelinux/3.0/net8.0/cross/arm64) folder.

If a Dockerfile is shared across multiple architectures, then the `<architecture>` folder should be omitted.
For example, the [src\alpine\3.23\helix\Dockerfile](./src/alpine/3.23/helix/Dockerfile) is built for all supported architectures (amd64, arm64 and arm) therefore there is no architecture folder in its path.

### Manifest

The [manifest.json](./manifest.json) contains metadata used by the build infrastructure to produce the container images.
The metadata describes which Dockerfiles to build, what tags to produce, where to publish the images, etc.
It is critical that the manifest gets updated appropriately when Dockerfiles are added/removed.
The manifest at the root of the repo represents the global manifest.
It has references to sub-manifests within each of the OS folders (e.g. [src/alpine/manifest.json](./src/alpine/manifest.json)).
When adding or modifying entries for Dockerfiles, those changes should be made to the appropriate OS-specific sub-manifest file.
Each Dockerfile will have an entry that looks like the following.

```json
{
  "platforms": [
    {
      "dockerfile": "src/alpine/3.23/amd64",
      "os": "linux",
      "osVersion": "alpine3.23",
      "tags": {
        "alpine-3.23-amd64": {}
      }
    }
  ]
},
{
  "platforms": [
    {
      "architecture": "amd64",
      "dockerfile": "src/alpine/3.23/helix",
      "os": "linux",
      "osVersion": "alpine3.23",
      "tags": {
        "alpine-3.23-helix-amd64": {}
      }
    }
  ]
},
```

- `architecture` - Architecture of the image: amd64 (default), arm, arm64
- `dockerfile` - Relative path to the Dockerfile to build
- `os` - OS the image is based on: linux, windows
- `osVersion` - Version of the `os` the image is based on
- `tags` - Collection of tags to create for the image
- `variant` - Architecture variant of the image

> [!Note]
> The position in manifest determines the sequence in which the image will be built.

### Code Owner Responsibilities

- **Code reviews** - Code review all changes made to the owned Dockerfiles.
- **Respond to build breaks** - It is possible for a Dockerfile to regress and cause a build break.
When this occurs, the code owner is responsible for addressing the break.
See [Responding to Build Breaks](#responding-to-build-breaks) for additional details.
- **Address CVEs** - When fixable CVEs are reported that require Dockerfiles changes, the code owner is responsible for mitigating the CVE.
- **Remove EOL distros** - Remove or update Dockerfiles based on EOL distros.

Whenever a Dockerfile change is required:

- An issue will be opened and the CODEOWNER will be mentioned.
- The CODEOWNER is responsible for implementing a fix in a timely fashion.

### Image-Builder

The underlying tool used to build the Dockerfiles is called Image-Builder.
Its source is located at [dotnet/docker-tools](https://github.com/dotnet/docker-tools)

## Repo Maintainer Procedures

### Responding to Build Breaks

When a Dockerfile build break occurs the following steps are to be taken:

1. Create a new issue detailing the break.  @mention the appropriate [CODEOWNER](./CODEOWNERS).
2. If the break is blocking automatic rebuilds or blocking the development/release of new changes (judgement decision),
then remove the Dockerfile from the build by deleting the [manifest entry](#manifest).
Note the build disablement in the build break issue.

## Support

This repo is unsupported.
