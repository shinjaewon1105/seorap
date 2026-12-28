/* 켜져 있는 서랍과 이야기하는 통로. 한 줄에 JSON 하나를 보내면 한 줄로 답한다.
   앱이 꺼져 있으면 알림 영역에서 조용히 켠 다음 보낸다. 자료 파일(events.json)은 건드리지 않는다. */
'use strict';
const fs = require('fs');
const net = require('net');
const path = require('path');
const crypto = require('crypto');
const { spawn } = require('child_process');

// 서랍.exe 찾기: 환경 변수 SEORAP_EXE → 이 스크립트와 함께 깔린 것 → 이 저장소에서 만든 것 → 설치 파일이 까는 자리
const UP = path.join(__dirname, '..', '..', '..');
const EXES = [process.env.SEORAP_EXE, path.join(UP, '서랍.exe'), path.join(UP, 'native', 'app', '서랍.exe'),
  path.join(process.env.LOCALAPPDATA || '', 'Programs', '서랍', '서랍.exe')].filter(Boolean);
const EXE = EXES.find((f) => fs.existsSync(f)) || EXES[EXES.length - 1];
const APP = path.dirname(EXE);
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

// 진짜 앱은 Seorap.main, 시험용 사본(--data)은 자료 폴더 이름으로 만든 이름
function pipeName(data) {
  if (!data) return '\\\\.\\pipe\\Seorap.main';
  let dir = path.resolve(data);
  if (dir.includes('~')) try { dir = fs.realpathSync.native(dir); } catch (e) { }      // C:\Users\RUNNER~1 같은 짧은 이름은 앱처럼 긴 이름으로
  return '\\\\.\\pipe\\Seorap.' + crypto.createHash('sha1').update(dir.toLowerCase(), 'utf8').digest('hex').toUpperCase().slice(0, 12);
}

function once(name, req, timeout) {
  return new Promise((resolve, reject) => {
    const s = net.connect(name);
    let buf = Buffer.alloc(0), done = false;
    const end = (f, v) => { if (done) return; done = true; clearTimeout(t); s.destroy(); f(v); };
    const t = setTimeout(() => end(reject, new Error('서랍이 ' + timeout / 1000 + '초 동안 답하지 않았어요')), timeout);
    s.on('connect', () => s.write(JSON.stringify(req) + '\n'));
    s.on('data', (d) => {
      buf = Buffer.concat([buf, d]);
      const i = buf.indexOf(10);
      if (i < 0) return;
      try { end(resolve, JSON.parse(buf.subarray(0, i).toString('utf8'))); } catch (e) { end(reject, e); }
    });
    s.on('error', (e) => end(reject, e));
    s.on('close', () => end(reject, new Error('서랍이 답하기 전에 끊겼어요')));
  });
}

// 클로드 데스크톱 앱 안에서 바로 띄운 프로세스는 AppData 쓰기가 가려지므로 WMI 로 밖에서 띄운다
function start() {
  if (!fs.existsSync(EXE)) return Promise.reject(new Error('서랍.exe 를 못 찾았어요. 환경 변수 SEORAP_EXE 에 경로를 적어 주세요'));
  const q = (s) => "'" + s.replace(/'/g, "''") + "'";
  const script = `$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = ${q('"' + EXE + '" --hidden')}; CurrentDirectory = ${q(APP)} }; exit [int]$r.ReturnValue`;
  return new Promise((resolve, reject) => {
    const p = spawn('powershell.exe', ['-NoProfile', '-NonInteractive', '-EncodedCommand', Buffer.from(script, 'utf16le').toString('base64')], { windowsHide: true, stdio: 'ignore' });
    p.on('error', reject);
    p.on('exit', (c) => (c === 0 ? resolve() : reject(new Error('서랍을 켜지 못했어요 (' + c + ')'))));
  });
}

const gone = (e) => e && (e.code === 'ENOENT' || e.code === 'ECONNREFUSED');
/** opt: { data: 시험용 자료 폴더, timeout: ms, start: false 면 꺼져 있을 때 켜지 않는다 } */
async function send(req, opt = {}) {
  const name = pipeName(opt.data), timeout = opt.timeout || 60000;
  let started = false;
  for (let i = 0; ; i++) {
    try { return await once(name, req, timeout); }
    catch (e) {
      if (e.code === 'EBUSY' && i < 40) { await sleep(100); continue; }
      if (!gone(e)) throw e;
      if (opt.data || opt.start === false) throw new Error('서랍이 꺼져 있어요');
      if (!started) { await start(); started = true; i = 0; }
      if (i > 100) throw new Error('서랍을 켰는데 통로가 열리지 않아요');
      await sleep(200);
    }
  }
}

module.exports = { send, start, APP, EXE, pipeName, sleep };
