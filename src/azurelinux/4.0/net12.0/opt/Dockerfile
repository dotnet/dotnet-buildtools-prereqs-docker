FROM mcr.microsoft.com/azurelinux/core:4 AS builder

RUN dnf update -y && \
    dnf install -y \
        # Common dependencies
        bzip2 \
        ca-certificates \
        git \
        gnupg2 \
        openssl \
        tar \
        util-linux \
        wget2-wget \
        xz \
        # LLVM Build tools
        binutils \
        clang \
        gcc \
        make \
        cmake \
        diffutils \
        glibc-devel \
        kernel-headers \
        texinfo \
        zlib-ng-compat-devel \
    && dnf clean all

# Steps copied (mostly, changed target archs) from crossdeps Dockerfile: https://github.com/dotnet/dotnet-buildtools-prereqs-docker/blob/main/src/azurelinux/4.0/net12.0/crossdeps-builder/amd64/Dockerfile
# 1. Obtain signing keys used to sign llvm sources
COPY signing-keys/llvm-tobias-hieta.asc ./release-keys.asc
RUN gpg --batch --dearmor --output llvm-release-keyring.gpg release-keys.asc && \
    rm release-keys.asc && \
# 2. Download llvm sources and signature, and verify signature
    LLVM_VERSION=23.1.6 && \
    wget -O llvm-project.src.tar.xz.sig https://github.com/llvm/llvm-project/releases/download/llvmorg-${LLVM_VERSION}/llvm-project-${LLVM_VERSION}.src.tar.xz.sig && \
    echo "08b4a9ccba92e82e50b9efaf4f1c832d071b708e073308d6d72472e879366d80 llvm-project.src.tar.xz.sig" | sha256sum -c && \
    wget -O llvm-project.src.tar.xz https://github.com/llvm/llvm-project/releases/download/llvmorg-${LLVM_VERSION}/llvm-project-${LLVM_VERSION}.src.tar.xz && \
    echo "d3b86ab29cfb4445a6652e5c2642ccc75e04e38084dde3701d323320f35a31da llvm-project.src.tar.xz" | sha256sum -c && \
    gpgv --keyring ./llvm-release-keyring.gpg llvm-project.src.tar.xz.sig llvm-project.src.tar.xz && \
    rm llvm-project.src.tar.xz.sig llvm-release-keyring.gpg

# Build LLVM cross-toolchain (with support for targeting x86/x64, arm64, arm, s390x and ppc64le architectures)
RUN mkdir llvm-project.src && \
    tar -xf llvm-project.src.tar.xz --directory llvm-project.src --strip-components=1 && \
    rm llvm-project.src.tar.xz && \
    mkdir build && cd build && \
    cmake ../llvm-project.src/llvm \
        -DCMAKE_INSTALL_PREFIX=/opt/llvm \
        -DCMAKE_BUILD_TYPE=Release \
        -DCMAKE_C_COMPILER=clang \
        -DCMAKE_CXX_COMPILER=clang++ \
        -DLLVM_TARGETS_TO_BUILD="X86;AArch64;ARM" \
        -Wno-dev && \
    make -j $(getconf _NPROCESSORS_ONLN) && \
    make install


FROM mcr.microsoft.com/azurelinux/core:4

RUN dnf update -y && \
    dnf install -y \
        # Common dependencies
        bzip2 \
        ca-certificates \
        git \
        openssl \
        tar \
        util-linux \
        pam \
        sudo \
        wget2-wget \
        xz \
        shadow-utils \
        # Runtime dependencies
        icu

# Install LLVM that we built from source
COPY --from=builder /opt/llvm /usr/local
