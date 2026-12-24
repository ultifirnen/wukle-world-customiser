#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
steam="${STEAM_COMMON:-$HOME/.local/share/Steam/steamapps/common}"
game="$steam/White Knuckle"
managed="$game/White Knuckle_Data/Managed"
bep="${BEPINEX_DLL:-$game/BepInEx/core/BepInEx.dll}"
if [[ ! -f "$bep" && -z "${BEPINEX_DLL:-}" ]]; then
    bep="$steam/Rain World/BepInEx/core/BepInEx.dll"
fi
mkdir -p build
files=("$bep" "$(dirname "$bep")/0Harmony.dll")
for lib in Assembly-CSharp ALINE Drawing mscorlib System System.Core netstandard UnityEngine UnityEngine.CoreModule UnityEngine.AssetBundleModule UnityEngine.IMGUIModule UnityEngine.TextRenderingModule UnityEngine.ParticleSystemModule Unity.Postprocessing.Runtime UnityEngine.PhysicsModule UnityEngine.SpriteMaskModule UnityEngine.UI UnityEngine.UIModule; do
    files+=("$managed/$lib.dll")
done
for file in "${files[@]}" WorldCustomizer.cs Menu.cs Atmosphere.cs Glow.cs Cosmetics.cs Presets.cs View.cs OutlineShader.cs Rain.cs Bracelets.cs Performance.cs Sky.cs Shafts.cs HandStyle.cs Hud.cs; do
    [[ -s "$file" ]] || { echo "Не найден файл $file" >&2; exit 1; }
done
echo "BepInEx для компиляции — $bep"
[[ ${1:-} != --check ]] || exit 0
if [[ -x "${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/6000.3.28f1/Editor/Unity}" && ShaderProject/Assets/HandEdge.shader -nt build/wc-outline.bundle ]]; then
    ./build-shader.sh || echo 'Пропускаю пакет шейдера, доступен запасной контур.' >&2
fi
mkdir -p build/staging
rm -f build/staging/WorldCustomizer.dll
args=(-noconfig -nostdlib -target:library -optimize+ -out:build/staging/WorldCustomizer.dll)
if command -v mcs >/dev/null; then
    compiler=(mcs)
    for file in "${files[@]}"; do args+=("-r:$file"); done
else
    proton="$steam/Proton 11.0/files"
    compiler=("$proton/bin/wine" "$proton/share/wine/mono/wine-mono-11.3.0/lib/mono/4.5/mcs.exe")
    export WINEPREFIX="$PWD/build/wine"
    for file in "${files[@]}"; do args+=("-r:Z:${file//\//\\}"); done
fi
"${compiler[@]}" "${args[@]}" WorldCustomizer.cs Menu.cs Atmosphere.cs Glow.cs Cosmetics.cs Presets.cs View.cs OutlineShader.cs Rain.cs Bracelets.cs Performance.cs Sky.cs Shafts.cs HandStyle.cs Hud.cs
test -s build/staging/WorldCustomizer.dll
mv build/staging/WorldCustomizer.dll build/WorldCustomizer.dll
echo "Готово — $PWD/build/WorldCustomizer.dll"
if [[ ${1:-} == --install ]]; then
    test -s "$game/BepInEx/core/BepInEx.dll" || { echo 'Сначала установи BepInEx 5 в White Knuckle'; exit 1; }
    install -Dm644 build/WorldCustomizer.dll "$game/BepInEx/plugins/WorldCustomizer.dll"
    if [[ -s build/wc-outline.bundle ]]; then
        install -Dm644 build/wc-outline.bundle "$game/BepInEx/plugins/wc-outline.bundle"
    fi
    config="$game/BepInEx/config/ult.whiteknuckle.world.cfg"
    if [[ -f "$config" ]]; then
        # Drop obsolete sections only once the replacement DLL is installed.
        python3 - "$config" <<'PYCFG'
from pathlib import Path
import re,sys
cfg=Path(sys.argv[1])
raw=cfg.read_bytes()
updated=re.sub(rb'(?ms)^\[(?:Injector|Breakcore|Items|Holds|View|Effects)\]\r?\n.*?(?=^\[|\Z)',b'',raw)
updated=re.sub(rb'(?m)^Module(?:3|4|7|9|10|11) = [^\n]*\n?',b'',updated)
# Migrate only the old default accent. Preserve user-selected colors.
updated=re.sub(rb'(?m)(^# Default value: 9170FFFF\r?\nAccent = )9170FFFF(?=\r?$)',rb'\g<1>6EE0C2FF',updated)
if updated!=raw:
    tmp=cfg.with_suffix(".cfg.tmp")
    tmp.write_bytes(updated)
    tmp.replace(cfg)
PYCFG
    fi
fi
