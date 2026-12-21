# Only pinned public dependencies and local source files enter these build stages.
FROM docker.io/library/node@sha256:57701ab7c5e907b8a28c043c4ae5dad66156fc2016bc05602f07d688cf2c0202 AS web
WORKDIR /web
COPY apps/web/package*.json ./
RUN --mount=type=secret,id=lab_ca \
    if [ -f /run/secrets/lab_ca ]; then export NODE_EXTRA_CA_CERTS=/run/secrets/lab_ca; fi && \
    npm ci --ignore-scripts --engine-strict --no-fund --no-audit --registry=https://registry.npmjs.org
COPY apps/web/ ./
RUN npm run build

FROM scratch AS code
COPY global.json Directory.Build.props /
COPY src/ /src/

FROM mcr.microsoft.com/dotnet/sdk@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS backend
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_PROCESSOR_COUNT=4 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
RUN --mount=type=bind,from=code,target=/source,rw --mount=type=secret,id=lab_ca \
    cd /source && \
    if [ -f /run/secrets/lab_ca ]; then export SSL_CERT_FILE=/run/secrets/lab_ca; fi && \
    dotnet publish src/Host/Migrator -c Release -p:RestoreLockedMode=true -o /migrator && \
    dotnet publish src/Host/Web -c Release -p:RestoreLockedMode=true -o /host

FROM docker.io/library/python@sha256:632b142d1919e68b62ff253ce73cec78dc0ea7ae7809f096f50e36311ac3d0b2 AS python
FROM mcr.microsoft.com/dotnet/aspnet@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4
WORKDIR /lab
# Copy only from build stages. Keep the SDK, package caches and build-time CA out of the runtime.
RUN --mount=type=bind,target=/input --mount=type=bind,from=python,source=/usr/local,target=/python \
    --mount=type=bind,from=web,target=/frontend \
    --mount=type=bind,from=backend,target=/backend \
    mkdir -p apps infrastructure/docker tests /usr/local/bin && \
    cp -r /python/lib /usr/local/ && cp /python/bin/python3.12 /usr/local/bin/python3 && \
    cp /frontend/usr/local/bin/node /usr/local/bin/node && cp -r /frontend/web apps/web && \
    cp -r /backend/host /backend/migrator . && \
    cp /input/infrastructure/docker/host-roles.sql infrastructure/docker/ && \
    cp -r /input/tools . && cp -r /input/tests/integration tests/ && chmod -R a+rX /lab
ENV LD_LIBRARY_PATH=/usr/local/lib
USER 1654:1654
ENTRYPOINT ["python3", "-IBu", "tools/test_lab.py"]
