#!/usr/bin/env bash
# Compile only the three unmodified private sources and this standalone probe.
set -euo pipefail
dest=$(realpath "$1")
mkdir "$dest/probe" "$dest/peer" "$dest/probe-src"
mkdir -p "$dest/peer/tools" "$dest/peer/tests/project"
cp src/Modules/Scheduling/Infrastructure/Routing/Regional{Ipc,Client,Peer}.cs qa/regional-engine/Probe.cs "$dest/probe-src"
cp tools/routing_{activation,ipc,region}.py "$dest/peer/tools"
cp tests/project/{test_routing_ipc.py,routing_ipc_vectors.json} "$dest/peer/tests/project"
touch "$dest/peer/tools/__init__.py" "$dest/peer/tests/__init__.py" "$dest/peer/tests/project/__init__.py"
cp qa/regional-engine/server.py "$dest/peer"
cat > "$dest/probe-src/Probe.csproj" <<'XML'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <UseAppHost>false</UseAppHost>
  </PropertyGroup>
</Project>
XML
dotnet restore "$dest/probe-src/Probe.csproj" -p:Configuration=Release \
  -p:NuGetAudit=true -p:NuGetAuditMode=all -m:1 --nologo
python3 -IB - "$dest/probe-src/obj/project.assets.json" <<'PY'
import json, sys
with open(sys.argv[1], encoding="utf-8") as stream:
    assets = json.load(stream)
audit = assets["project"]["restore"]["restoreAuditProperties"]
if (assets["libraries"] != {} or assets["targets"] != {"net10.0": {}}
        or assets["projectFileDependencyGroups"] != {"net10.0": []}
        or audit["enableAudit"] != "true" or audit["auditMode"] != "all"):
    raise SystemExit("Expected audited SDK probe without package dependencies")
print("Verified SDK probe with zero package references and audit mode all")
PY
dotnet build "$dest/probe-src/Probe.csproj" -c Release --no-restore --nologo -m:1 -p:UseSharedCompilation=false
cp "$dest/probe-src/bin/Release/net10.0/"Probe.{dll,runtimeconfig.json,deps.json} "$dest/probe"
chmod -R a+rX "$dest/probe" "$dest/peer"
