#!/usr/bin/env bash
# Construit artifacts/jellyfin-plugin-oidc_<version>.zip, prêt à décompresser dans le dossier plugins de Jellyfin.
set -euo pipefail
cd "$(dirname "$0")/.."

version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props)
out=artifacts/publish
rm -rf artifacts
dotnet publish src/Jellyfin.Plugin.Oidc -c Release -o "$out" --nologo

stage=artifacts/stage
mkdir -p "$stage"
cp "$out"/Jellyfin.Plugin.Oidc.dll "$out"/Duende.IdentityModel.OidcClient.dll "$out"/Duende.IdentityModel.dll "$stage"/
python3 - "$version" <<'PY'
import json, sys, datetime
meta = json.load(open("meta.json"))
meta["version"] = sys.argv[1]
meta["timestamp"] = datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
json.dump(meta, open("artifacts/stage/meta.json", "w"), indent=2, ensure_ascii=False)
PY

zip="artifacts/jellyfin-plugin-oidc_${version}.zip"
(cd "$stage" && zip -q -X "../$(basename "$zip")" ./*)
md5sum "$zip" | cut -d' ' -f1 > "$zip.md5"
echo "$zip"
