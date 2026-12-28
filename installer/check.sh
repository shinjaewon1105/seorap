#!/bin/sh
# 만든 설치 파일을 실제로 깔아 보고 확인한다.
#   sh installer/check.sh          임시 폴더에 파일만 깔아 본다. 이 컴퓨터의 서랍과 시작 메뉴는 건드리지 않는다
#   sh installer/check.sh --full   보통 자리에 진짜로 깔고, 켜진 채 새로 깔고, 지운다. 서랍이 없는 컴퓨터에서만 (깃허브의 빌드 컴퓨터)
cd "$(dirname "$0")" || exit 1
export MSYS_NO_PATHCONV=1
SETUP=./out/seorap-setup.exe
T=$(mktemp -d) || exit 1
W=$(cygpath -m "$T")
bad=0
ok() { if eval "$2"; then echo "  o $1"; else echo "  X $1"; bad=1; fi; }
gone() { for i in $(seq 40); do [ -e "$1" ] || return 0; sleep 0.25; done; return 1; }

# ── 파일만 깔아 보기 ──
I="$T/inst"
"$SETUP" /S /FILESONLY "/D=$(cygpath -w "$I")"
ok "깔린다" '[ -f "$I/서랍.exe" ] && [ -f "$I/제거.exe" ]'
"$I/서랍.exe" --data "$W/self" --selftest "날짜 읽기" "한 줄 입력" "폴더 연동" "통로"
ok "깔린 앱의 자체 시험 ($(grep 통과 "$T/self/selftest.txt"))" 'grep -q "실패 0" "$T/self/selftest.txt"'

CLI="$(cygpath -m "$I")/claude/seorap-link/scripts"
"$I/서랍.exe" --data "$W/live" --hidden &
for i in $(seq 40); do node "$CLI/seorap.js" status --data "$W/live" > /dev/null 2>&1 && break; sleep 0.25; done
node "$CLI/seorap.js" add --text "금요일까지 물리 보고서" --data "$W/live" > "$T/add.txt" 2>&1
ok "명령줄로 과제를 넣는다" 'grep -q "물리 보고서" "$T/add.txt"'
printf '%s\n' '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}' '{"jsonrpc":"2.0","id":2,"method":"tools/list"}' '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"list","arguments":{}}}' \
  | SEORAP_DATA="$W/live" node "$CLI/seorap-mcp.js" > "$T/mcp.txt" 2>&1
ok "MCP 로 그 과제가 보인다" 'grep -q "\"id\":2,.*attach" "$T/mcp.txt" && grep "\"id\":3," "$T/mcp.txt" | grep -q "물리 보고서"'
node "$CLI/seorap.js" quit --data "$W/live" > /dev/null || { echo "  X 앱을 끄지 못했다"; bad=1; kill %1 2> /dev/null; }
wait

echo "내가 둔 것" > "$I/내 파일.txt"
"$SETUP" /S /FILESONLY "/D=$(cygpath -w "$I")"
ok "다시 깔아도 된다" '[ -f "$I/서랍.exe" ] && [ -f "$I/내 파일.txt" ]'
"$I/제거.exe" /S /FILESONLY; gone "$I/제거.exe"
ok "지우면 넣은 것만 없어진다" '[ "$(ls "$I")" = "내 파일.txt" ]'

# ── 진짜로 깔기 ──
if [ "$1" = --full ]; then
  L=$(cygpath -u "$LOCALAPPDATA"); A=$(cygpath -u "$APPDATA"); D="$L/Programs/서랍"
  MENU="$A/Microsoft/Windows/Start Menu/Programs/서랍.lnk"; SEND="$A/Microsoft/Windows/SendTo/서랍.lnk"
  KEY='HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Seorap'
  [ -e "$D" ] || [ -e "$L/서랍" ] && { echo "이미 서랍이 있어서 멈춰요: $D"; exit 1; }
  "$SETUP" /S
  ok "보통 자리에 깔린다" '[ -f "$D/서랍.exe" ] && [ -f "$MENU" ] && reg query "$KEY" /v DisplayVersion > /dev/null'
  C="$(cygpath -m "$D")/claude/seorap-link/scripts/seorap.js"
  node "$C" add "처음 넣은 과제" --date 내일 > "$T/first.txt" 2>&1
  ok "꺼져 있어도 켜서 넣는다" 'grep -q "처음 넣은 과제" "$T/first.txt"'
  ok "보내기 메뉴가 생긴다" 'for i in $(seq 40); do [ -f "$SEND" ] && break; sleep 0.25; done; [ -f "$SEND" ]'
  "$SETUP" /S; r=$?
  ok "켜져 있어도 저장하고 끈 뒤 새로 깐다" '[ $r = 0 ] && [ -f "$D/서랍.exe" ] && grep -q "처음 넣은 과제" "$L/서랍/data/events.json"'
  node "$C" list > "$T/again.txt" 2>&1
  ok "새로 깔아도 과제가 그대로 있다" 'grep -q "처음 넣은 과제" "$T/again.txt"'
  "$D/제거.exe" /S; gone "$D"
  ok "지우면 흔적이 없다" '[ ! -e "$D" ] && [ ! -e "$MENU" ] && [ ! -e "$SEND" ] && ! reg query "$KEY" > /dev/null 2>&1'
  ok "지워도 과제 자료는 남는다" 'grep -q "처음 넣은 과제" "$L/서랍/data/events.json"'
fi
[ $bad = 0 ] && rm -rf "$T" || { echo "실패한 것이 있어요. 자세히: $T"; for f in add mcp first again; do [ -f "$T/$f.txt" ] && echo "[$f]" && head -c 600 "$T/$f.txt"; done; }
exit $bad
