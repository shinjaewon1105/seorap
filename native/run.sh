#!/bin/sh
# 눈으로 볼 때: 빌드하고, 지금 자료의 사본으로 시험용 창을 따로 띄운다. 진짜 앱과 자료는 건드리지 않는다.
cd "$(dirname "$0")" || exit 1
D="$(cygpath -m "${TEMP:-/tmp}")/seorap-run"
powershell -NoProfile -Command "Get-Process | Where-Object { \$_.Path -like '*\\서랍\\native\\bin\\*' } | Stop-Process -Force"
dotnet build -c Release -v q -nologo 2>&1 | grep -E "error" | sed 's/\[.*//' | sort -u | head -30
[ -d "$D" ] && [ "$1" != fresh ] || { rm -rf "$D"; mkdir -p "$D"; cp ../data/events.json ../data/settings.json "$D/" 2>/dev/null; }
(./bin/Release/net10.0-windows/win-x64/서랍.exe --data "$D" > /dev/null 2>&1 &)
echo "시험용 창을 띄웠어요. 자료: $D (새로 받으려면 sh run.sh fresh)"
