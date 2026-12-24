#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
editor="${UNITY_EDITOR:-$HOME/Unity/Hub/Editor/6000.3.28f1/Editor/Unity}"
if [[ ! -x "$editor" ]]; then
    echo "Unity 6000.3.28f1 с поддержкой сборки Windows не найден. Укажите UNITY_EDITOR." >&2
    exit 1
fi
mkdir -p build
"$editor" -batchmode -quit -projectPath "$PWD/ShaderProject" -buildTarget Win64 -executeMethod BuildOutline.Run -logFile "$PWD/build/shader.log"
test -s build/wc-outline.bundle
