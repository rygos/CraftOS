# Test-only synthetic probe, deliberately outside the ERP/installer images.
FROM mcr.microsoft.com/dotnet/sdk@sha256:75e4e163eab3277548a21815b44d3ac4aef3ecfd86150ab7543ba9074555dc2e AS build
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_GENERATE_ASPNET_CERTIFICATE=false
WORKDIR /source
COPY global.json Directory.Build.props ./
COPY src/Integrations/Tabular/ src/Integrations/Tabular/
COPY tools/probes/feedback-import/ tools/probes/feedback-import/
# No external packages or new dependencies. The launcher disables RUN networking.
RUN test "$(dotnet --version)" = 10.0.405 && \
    dotnet restore tools/probes/feedback-import/CraftOS.FeedbackPreview.csproj --locked-mode \
        --source https://api.nuget.org/v3/index.json -p:NuGetAudit=true -p:NuGetAuditMode=all \
        -warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904,NU1905 && \
    dotnet publish tools/probes/feedback-import/CraftOS.FeedbackPreview.csproj -c Release --no-restore -o /publish && \
    chmod -R a+rX /publish

FROM mcr.microsoft.com/dotnet/aspnet@sha256:48d998547a4ababd526e52f9d11420393ca8671648025978813ec7f46feae8b4
WORKDIR /preview
COPY --from=build /publish/ ./
COPY tools/probes/feedback-import/check-isolation.sh ./check-isolation.sh
# Private staging is 0600; only the baked, fixed wrapper becomes readable.
RUN chmod 0644 /preview/check-isolation.sh
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 DOTNET_EnableDiagnostics=0
USER 1654:1654
ENTRYPOINT ["/bin/sh", "/preview/check-isolation.sh"]
