# Only pinned public dependencies and local source files enter these build stages.
FROM docker.io/library/node@sha256:57701ab7c5e907b8a28c043c4ae5dad66156fc2016bc05602f07d688cf2c0202 AS web
WORKDIR /web
COPY apps/web/package*.json ./
RUN --mount=type=secret,id=lab_ca \
    if [ -f /run/secrets/lab_ca ]; then export NODE_EXTRA_CA_CERTS=/run/secrets/lab_ca; fi && \
    npm ci --ignore-scripts --engine-strict --no-fund --no-audit --registry=https://registry.npmjs.org
COPY apps/web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS backend
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_PROCESSOR_COUNT=4 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
# COPY makes the source digest part of the parent of the publish step.
COPY global.json Directory.Build.props /source/
COPY src/ /source/src/
RUN --mount=type=secret,id=lab_ca \
    work=$(mktemp -d) && cp -R /source/. "$work/" && cd "$work" && \
    export NUGET_PACKAGES="$work/.packages" && \
    if [ -f /run/secrets/lab_ca ]; then export SSL_CERT_FILE=/run/secrets/lab_ca; fi && \
    dotnet publish src/Host/Migrator -c Release -p:RestoreLockedMode=true -o /publish/migrator && \
    dotnet publish src/Host/Web -c Release -p:RestoreLockedMode=true -o /publish/host && \
    chmod -R a+rX /publish && cd / && rm -r "$work"

FROM docker.io/library/python@sha256:632b142d1919e68b62ff253ce73cec78dc0ea7ae7809f096f50e36311ac3d0b2 AS python
FROM mcr.microsoft.com/dotnet/aspnet@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4
WORKDIR /lab
# Only runtime files belong in this stage. COPY tracks each input, including seed-only changes.
COPY --from=python /usr/local/lib/ /usr/local/lib/
COPY --from=python /usr/local/bin/python3.12 /usr/local/bin/python3
COPY --from=web /usr/local/bin/node /usr/local/bin/node
COPY --from=web /web/ apps/web/
COPY --from=backend /publish/ ./
COPY infrastructure/docker/host-roles.sql infrastructure/docker/
COPY tools/ tools/
COPY tests/integration/ tests/integration/
# Match chmod a+rX without copying unchanged files into another layer.
RUN find /lab \( ! -perm -444 -o \( -type d -o -perm /111 \) ! -perm -111 \) -exec chmod a+rX {} +
ENV LD_LIBRARY_PATH=/usr/local/lib
USER 1654:1654
ENTRYPOINT ["python3", "-IBu", "tools/test_lab.py"]
