FROM mcr.microsoft.com/dotnet-buildtools/prereqs:ubuntu-22.04-coredeps

# Install the base toolchain we need to build anything (clang, cmake, make and the like).
COPY .signing-keys/kitware-archive-key.asc /tmp/kitware-archive-key.asc
RUN apt-get update \
    && apt-get upgrade -y \
    && apt-get install -y \
        apt-transport-https \
        ca-certificates \
        gnupg \
        software-properties-common \
        wget \
    && apt-key add /tmp/kitware-archive-key.asc \
    && rm /tmp/kitware-archive-key.asc \
    && apt-add-repository 'deb https://apt.kitware.com/ubuntu/ jammy main' \
    && apt-get update \
    && apt-get install -y \
        binutils-arm-linux-gnueabihf \
        bison \
        bisonc++ \
        build-essential \
        cmake \
        cpio \
        debian-archive-keyring \
        debootstrap \
        flex \
        gdb \
        make \
        nasm \
        ninja-build \
        pigz \
        rpm2cpio \
        texinfo \
        libbz2-dev \
        libz-dev \
        liblzma-dev \
        libarchive-dev \
        libbsd-dev \
        libmpc-dev \
        libxml2-utils \
        libzstd-dev \
    && rm -rf /var/lib/apt/lists/*

# install llvm-toolchain using official script
RUN wget -O- https://apt.llvm.org/llvm.sh | bash -s -- 18 \
    && apt-get install -y \
        clang-tools-18 \
        liblldb-18-dev \
        llvm-18 \
    && rm -rf /var/lib/apt/lists/*
