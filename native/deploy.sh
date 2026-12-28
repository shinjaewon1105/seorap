#!/bin/sh
# 진짜 앱에 올린다: 자체 시험 통과 → 자료 백업 → 켜져 있는 서랍을 저장하고 끄게 함 → 새 판 넣기 → 다시 켜기(알림 영역)
cd "$(dirname "$0")" || exit 1
CLI=../claude/seorap-link/scripts/seorap.js
sh ./test.sh || { echo "시험이 실패해서 올리지 않았어요."; exit 1; }
node "$CLI" quit || exit 1
B="../data/백업/$(date +%Y%m%d-%H%M%S)"; mkdir -p "$B"; cp -p ../data/events.json ../data/settings.json "$B/"
ok=1
for i in 1 2 3 4 5 6; do dotnet publish -c Release -o app -v q -nologo > "$B/올리기.txt" 2>&1 && { ok=0; rm -f "$B/올리기.txt"; break; }; sleep 1; done
[ $ok = 0 ] || { echo "새 판을 넣지 못했어요: $B/올리기.txt"; }
node "$CLI" start && node "$CLI" status
# 백업은 최근 열 개만 (이름에 글자가 든 것은 남긴다)
ls -d ../data/백업/[0-9]*-[0-9][0-9][0-9][0-9][0-9][0-9] 2>/dev/null | sort | head -n -10 | while read -r d; do rm -rf "$d"; done
exit $ok
