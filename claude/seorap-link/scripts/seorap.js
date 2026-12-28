#!/usr/bin/env node
/* 서랍에 과제를 넣고 파일을 붙이는 명령줄 도구. 앱을 끄지 않는다.
   켜져 있는 앱에 통로(pipe.js)로 시키고, 꺼져 있으면 알림 영역에서 켠다. 바꾼 것은 앱 화면에 뜨고 undo 로 되돌린다.

   node seorap.js status
   node seorap.js list [검색어] [--all] [--json]
   node seorap.js show <과제> [--json]
   node seorap.js folders
   node seorap.js add "제목" --date 금요일 [--subject 과목] [--memo 글] [--event] [--copy] [파일...]
   node seorap.js add --text "금요일까지 물리 보고서" [파일...]
   node seorap.js attach <과제> 파일... [--remove 이름]... [--copy]      붙이기(예전 것을 떼면서)
   node seorap.js detach <과제> 이름...
   node seorap.js update <과제> [--title 글] [--date 날짜] [--subject 과목] [--memo 글] [--append 글]
   node seorap.js done|undone|delete|open <과제>
   node seorap.js weblink <과제> <주소> [--title 이름]
   node seorap.js subject <과목> <새 이름 또는 합칠 과목>
   node seorap.js tidy [--write]                                            어느 과제의 것도 아닌 빈 폴더 보기(치우기)
   node seorap.js undo
   node seorap.js start|quit|restart

   예전 모양도 된다(--write 가 없으면 미리보기):
   node seorap.js link --to <과제> [--remove 이름]... 파일... [--write]
   node seorap.js link --folder <과목> 파일... [--write]                    과제에 매이지 않은 파일을 과목 폴더로
   node seorap.js unlink --to <과제> 이름... [--write]

   <과제>: id, id 끝 5자 이상, 제목(일부). 여럿이면 후보를 보여 주고 아무것도 안 바꾼다.
   시험: --data <자료 사본 폴더> (그 사본으로 켜 둔 앱에 시킨다) */
'use strict';
const fs = require('fs');
const path = require('path');
const { send, start, sleep, EXE } = require('./pipe.js');

const argv = process.argv.slice(2);
const cmd = argv[0];
const opt = { remove: [], pos: [] };
const FLAGS = ['write', 'all', 'json', 'copy', 'event'];
const VALUES = ['to', 'folder', 'date', 'subject', 'memo', 'append', 'title', 'text', 'data', 'kind'];
for (let i = 1; i < argv.length; i++) {
  const a = argv[i], k = a.replace(/^--/, '');
  if (a === '--remove') opt.remove.push(argv[++i]);
  else if (a.startsWith('--') && FLAGS.includes(k)) opt[k] = true;
  else if (a.startsWith('--') && VALUES.includes(k)) opt[k] = argv[++i];
  else if (a.startsWith('--')) die('모르는 옵션: ' + a);
  else opt.pos.push(a);
}
function die(m, code = 1) { console.error('✗ ' + m); process.exit(code); }
const say = (s) => console.log(s);
const dday = (n) => (n === 0 ? 'D-day' : n > 0 ? 'D-' + n : 'D+' + -n);
const line = (e) => `${e.date} ${e.weekday} ${dday(e.days_left).padEnd(6)} ${e.done ? '✓' : ' '} ${e.title}${e.subject ? '  [' + e.subject + ']' : ''}${e.kind === '일정' ? '  (일정)' : ''}${e.files ? '  파일 ' + (Array.isArray(e.files) ? e.files.length : e.files) : ''}  ${e.id}`;
function full(e) {
  say(line(e));
  if (e.memo) say('    메모: ' + e.memo.replace(/\n/g, '\n          '));
  for (const f of e.files || []) say(`    ${f.missing ? '✗ 파일 없음 ' : f.waiting_to_move ? '(열려 있어서 나중에 옮김) ' : ''}${f.name}  [${f.path}]`);
  if (!(e.files || []).length) say('    붙은 파일 없음');
  for (const l of e.links || []) say(`    링크 ${l.title}  ${l.url}`);
  if (e.folder) say('    폴더: ' + e.folder);
}
async function ask(req, quiet) {
  const r = await send(req, { data: opt.data });
  if (r.ok) return r;
  if (quiet) return null;
  console.error('✗ ' + r.error);
  for (const c of r.candidates || []) console.error('  ' + line(c));
  process.exit(2);
}
function files(l) {
  const out = l.map((f) => path.resolve(f));
  for (const f of out) if (!fs.existsSync(f)) die('파일이 없어요: ' + f, 2);
  return out;
}
const need = (v, m) => (v ? v : die(m));
async function change(req) {
  const r = await ask(req);
  if (opt.json) return say(JSON.stringify(r, null, 1));
  say('✓ ' + r.did);
  if (r.item) full(r.item);
  for (const p of [].concat(r.moved_to || [])) say('    뗀 파일이 돌아간 곳: ' + p);
}

// 과목 폴더에 그냥 두기 — 과제에 매이지 않은 파일
async function toFolder() {
  const r = await ask({ cmd: 'folders' });
  const dir = path.join(r.root, ...opt.folder.split(/[\\/]/).filter(Boolean).map((s) => s.replace(/[<>:"|?*]/g, ' ').trim()));
  const l = files(opt.pos);
  if (!l.length) die('파일을 주세요');
  for (const f of l) {
    let to = path.join(dir, path.basename(f));
    if (path.resolve(path.dirname(f)).toLowerCase() === dir.toLowerCase()) { say('· 이미 그 폴더에 있어요: ' + f); continue; }
    const e = path.parse(to);
    for (let n = 2; fs.existsSync(to); n++) to = path.join(e.dir, `${e.name} (${n})${e.ext}`);
    if (!opt.write) { say(`→ ${f}\n   ${to}`); continue; }
    fs.mkdirSync(dir, { recursive: true });
    if (opt.copy) fs.copyFileSync(f, to);
    else try { fs.renameSync(f, to); } catch (x) { if (x.code !== 'EXDEV') throw x; fs.copyFileSync(f, to); fs.unlinkSync(f); }
    say('✓ 옮겼어요: ' + to);
  }
  if (!opt.write) say('\n(미리보기예요. 하려면 --write)');
}
async function oldLink() {
  if (opt.folder) { if (cmd === 'unlink') die('과목 폴더의 파일은 탐색기에서 빼면 돼요'); return toFolder(); }
  const to = need(opt.to, '--to <과제> 를 주세요');
  const names = cmd === 'unlink' ? opt.pos : opt.remove, l = cmd === 'link' ? files(opt.pos) : [];
  if (cmd === 'link' && !l.length) die('붙일 파일을 주세요');
  if (cmd === 'unlink' && !names.length) die('뗄 파일 이름을 주세요');
  if (opt.write) return change(cmd === 'link' ? { cmd: 'attach', id: to, files: l, remove: names, copy: !!opt.copy } : { cmd: 'detach', id: to, files: names });
  const e = (await ask({ cmd: 'show', id: to })).item;
  say(line(e));
  for (const n of names) {
    const k = n.toLowerCase();
    const same = e.files.filter((f) => f.name.toLowerCase() === k || f.path.toLowerCase() === k.replace(/\//g, '\\'));
    const hit = same.length ? same : e.files.filter((f) => f.name.toLowerCase().includes(k));
    say(hit.length === 1 ? '  − 떼기  ' + hit[0].name : `  ✗ "${n}" 에 맞는 파일이 ${hit.length}개예요`);
  }
  for (const f of l) say('  ＋ 붙이기  ' + f);
  say('\n(미리보기예요. 하려면 --write)');
}

async function main() {
  const id = opt.pos[0];
  switch (cmd) {
    case 'status': {
      const r = await ask({ cmd: 'status' });
      say(`서랍이 켜져 있어요. 남은 과제 ${r.open}개, 다가오는 일정 ${r.events}개, 확인할 '찾은 것' ${r.found}개\n자료: ${r.data_dir}\n파일: ${r.files_root}`);
      break;
    }
    case 'list': {
      const r = await ask({ cmd: 'list', query: opt.pos.join(' '), all: !!opt.all, kind: opt.kind });
      if (opt.json) return say(JSON.stringify(r.items, null, 1));
      if (!r.count) say('맞는 과제가 없어요.' + (opt.all ? '' : ' (끝낸 것까지 보려면 --all)'));
      for (const e of r.items) say(line(e));
      break;
    }
    case 'show': {
      const r = await ask({ cmd: 'show', id: need(opt.pos.join(' '), '어느 과제인지 주세요') });
      if (opt.json) return say(JSON.stringify(r.item, null, 1));
      full(r.item);
      if (r.item.notice) say('    ── 원문 ──\n' + r.item.notice.replace(/^/gm, '    '));
      break;
    }
    case 'folders': { const r = await ask({ cmd: 'folders' }); say(r.root); for (const f of r.subjects) say(`  ${f.name}  ${f.items}개`); break; }
    case 'add': {
      const title = opt.text ? opt.title : need(id, '제목을 주세요');
      await change({ cmd: 'add', text: opt.text, title, date: opt.date, subject: opt.subject, memo: opt.memo, kind: opt.event ? '일정' : opt.kind, copy: !!opt.copy, files: files(opt.text ? opt.pos : opt.pos.slice(1)) });
      break;
    }
    case 'attach': await change({ cmd: 'attach', id: need(id, '어느 과제인지 주세요'), files: files(opt.pos.slice(1)), remove: opt.remove, copy: !!opt.copy }); break;
    case 'detach': await change({ cmd: 'detach', id: need(id, '어느 과제인지 주세요'), files: opt.pos.slice(1) }); break;
    case 'update': await change({ cmd: 'update', id: need(id, '어느 과제인지 주세요'), title: opt.title, date: opt.date, subject: opt.subject, memo: opt.memo, append: opt.append, kind: opt.event ? '일정' : opt.kind }); break;
    case 'done': case 'undone': await change({ cmd: 'update', id: need(id, '어느 과제인지 주세요'), done: cmd === 'done' }); break;
    case 'delete': await change({ cmd: 'delete', id: need(id, '어느 과제인지 주세요') }); break;
    case 'weblink': await change({ cmd: 'link', id: need(id, '어느 과제인지 주세요'), url: need(opt.pos[1], '주소를 주세요'), title: opt.title }); break;
    case 'open': await change({ cmd: 'open', id: need(id, '어느 과제인지 주세요') }); break;
    case 'subject': {
      const r = await ask({ cmd: 'subject', from: need(id, '어느 과목인지 주세요'), to: need(opt.pos[1], '새 이름을 주세요') });
      say('✓ ' + r.did); for (const e of r.items || []) say('  ' + line(e));
      break;
    }
    case 'tidy': { const r = await ask({ cmd: 'tidy', write: !!opt.write }); say(r.did); for (const f of r.folders) say('  ' + f); if (r.folders.length && !opt.write) say('치우려면 --write'); break; }
    case 'undo': await change({ cmd: 'undo' }); break;
    case 'link': case 'unlink': await oldLink(); break;
    case 'start': await ask({ cmd: 'status' }); say('켜져 있어요.'); break;
    case 'quit': case 'restart': {
      let on = true;
      try { await send({ cmd: 'quit' }, { data: opt.data, start: false }); } catch (e) { on = false; }
      for (let i = 0; on && i < 50; i++) { await sleep(200); try { await send({ cmd: 'status' }, { data: opt.data, start: false, timeout: 2000 }); } catch (e) { on = false; } }
      if (on) die('서랍이 꺼지지 않아요');
      if (cmd === 'quit') return say('껐어요.');
      await sleep(500); await start(); await ask({ cmd: 'status' }); say('다시 켰어요. (' + EXE + ')');
      break;
    }
    default: say(fs.readFileSync(__filename, 'utf8').match(/\/\*([\s\S]*?)\*\//)[1].replace(/^ {3}/gm, '').trim()); if (cmd) process.exit(1);
  }
}
main().catch((e) => die(e.message));
