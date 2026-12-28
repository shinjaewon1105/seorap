#!/bin/sh
# 빌드하고 지금 자료의 사본으로(자료가 없으면 빈 자료로) 자체 시험을 한다(네 묶음을 한꺼번에, 약 12초).
# 진짜 자료와 켜져 있는 앱은 건드리지 않는다. 하나라도 실패하면 끝남 값이 1.
cd "$(dirname "$0")" || exit 1
T="$(cygpath -m "${TEMP:-/tmp}")/seorap-test"
EXE=./bin/Release/net10.0-windows/win-x64/서랍.exe
out=$(dotnet build -c Release -v q -nologo 2>&1) || { echo "$out" | grep -E "error" | sed 's/\[.*//' | sort -u | head -30; exit 1; }
rm -rf "$T"
run() { n=$1; shift; mkdir -p "$T/$n"; cp ../data/events.json ../data/settings.json "$T/$n/" 2>/dev/null; "$EXE" --data "$T/$n" --selftest "$@"; }
run a "지금 자료" "날짜 읽기" "한 줄 입력" "긴 글에서 찾기" "카톡 글 읽기" "찾은 것" &
run b "폴더 연동" &
run c "채팅" "새 파일" &
run d "통로" "화면" &
wait
bad=0
for n in a b c d; do
  grep -E "^  X|통과|예외" "$T/$n/selftest.txt"
  grep -q "실패 0" "$T/$n/selftest.txt" && ! grep -qE "^  X|예외" "$T/$n/selftest.txt" || bad=1
done
[ $bad = 0 ] && rm -rf "$T" || echo "실패한 것이 있어요. 자세히: $T"
exit $bad
