#!/bin/sh
# 설치 파일 만들기:  sh installer/build.sh [버전]   →  installer/out/seorap-setup.exe
# .NET 런타임까지 함께 넣어서 받는 사람은 아무것도 먼저 깔지 않아도 된다.
# NSIS 3 이 있어야 한다. 보통 자리에 없으면 MAKENSIS=경로 로 알려 준다.
cd "$(dirname "$0")" || exit 1
V=${1:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' ../native/Seorap.csproj)}
NSIS=${MAKENSIS:-$(command -v makensis || echo "/c/Program Files (x86)/NSIS/makensis.exe")}
[ -x "$NSIS" ] || { echo "NSIS 를 못 찾았어요: $NSIS"; exit 1; }

rm -rf out && mkdir -p out || exit 1
# native/bin 에 런타임이 섞이면 test.sh 의 앱이 안 켜지므로 소스를 따로 복사해서 만든다
mkdir -p out/src/native && cp ../native/*.cs ../native/*.csproj out/src/native/ && cp -r ../build ../global.json out/src/ || exit 1
dotnet publish out/src/native/Seorap.csproj -c Release --self-contained true -o out/app -p:Version="$V" -v q -nologo || exit 1
mkdir -p out/app/claude && cp -r ../claude/. out/app/claude/ && cp ../LICENSE out/app/LICENSE.txt || exit 1

# 함께 넣는 .NET 런타임의 라이선스 글
P=$(cygpath -u "$(dotnet nuget locals global-packages -l | sed 's/^[^:]*: *//' | tr -d '\r')")
N=$(sed -n '/"Microsoft.NETCore.App"/{n;s/.*"version": *"\([^"]*\)".*/\1/p}' out/app/서랍.runtimeconfig.json | head -1)
for f in LICENSE.TXT THIRD-PARTY-NOTICES.TXT; do
  cp "$P/microsoft.netcore.app.runtime.win-x64/$N/$f" "out/app/dotnet-$f" || exit 1
done

# 제거할 때 지울 파일 목록
( cd out/app && find . -type f | sed 's|^\./||; s|/|\\|g' | while IFS= read -r f; do printf 'Delete "$INSTDIR\\%s"\n' "$f"; done
  find . -mindepth 1 -type d | sort -r | sed 's|^\./||; s|/|\\|g' | while IFS= read -r d; do printf 'RMDir "$INSTDIR\\%s"\n' "$d"; done ) > out/files.nsh
"$NSIS" -V2 -INPUTCHARSET UTF8 -DVERSION="$V" seorap.nsi || exit 1
echo "만들었어요: installer/out/seorap-setup.exe ($V, $(($(stat -c %s out/seorap-setup.exe) / 1048576))MB, 파일 $(grep -c ^Delete out/files.nsh)개)"
