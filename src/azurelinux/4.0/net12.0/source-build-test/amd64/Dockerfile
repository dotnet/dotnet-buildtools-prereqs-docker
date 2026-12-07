FROM mcr.microsoft.com/azurelinux/core:4 AS installer

ARG PIP_INDEX_URL
ENV PIP_INDEX_URL=${PIP_INDEX_URL}

ENV SCANCODE_VERSION=32.5.0

# Install dependencies for building pyicu wheel from source (dependency of scancode-toolkit)
RUN dnf update -y \
    && dnf install -y \
        binutils \
        gcc-c++ \
        glibc-devel \
        kernel-headers \
        libicu-devel \
        python3-devel \
    && dnf clean all

# Include scancode
# Install instructions: https://scancode-toolkit.readthedocs.io/en/latest/getting-started/install.html#installation-as-a-library-via-pip
# See latest release at https://github.com/nexB/scancode-toolkit/releases
# Pluggy 1.7 rejects the class-based hook specs used by Plugincode 32.0.0.
RUN python3 -m venv /venv \
    && source /venv/bin/activate \
    && pip install scancode-toolkit==$SCANCODE_VERSION pluggy==1.6.0


FROM mcr.microsoft.com/azurelinux/core:4

COPY --from=installer /venv /venv

# Install .NET runtime dependencies (inlined from runtime-deps) and scancode runtime dependencies.
# The .NET SDK itself is installed by the VMR (eng/common/dotnet.sh) at the version pinned in global.json.
RUN dnf update -y \
    && dnf install -y \
        bzip2 \
        ca-certificates \
        curl \
        git \
        gnupg2 \
        gzip \
        icu \
        krb5-libs \
        libgcc \
        libgomp \
        libstdc++ \
        openssl \
        openssl-libs \
        # provides PAM modules/config needed by 'su', required by Azure DevOps
        pam \
        python3 \
        # provides 'useradd', required by Azure DevOps
        shadow-utils \
        tar \
        tzdata \
        # provides 'su', required by Azure DevOps
        util-linux \
        xz \
        zlib-ng-compat \
    && dnf clean all

# Setup a script which executes scancode in the virtual environment
COPY <<SCANCODE /usr/local/bin/scancode
#!/bin/bash
set -euo pipefail
source /venv/bin/activate
scancode "\$@"
SCANCODE

RUN chmod +x /usr/local/bin/scancode \
    && scancode --help > /dev/null

# Clear PIP_INDEX_URL since it contains a short-lived token that should not persist in the final image
ENV PIP_INDEX_URL=
