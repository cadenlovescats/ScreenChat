// The chat window's look: one HTML page shown in a WebView2 control. Program.cs talks to it with small JSON messages.
static class Ui
{
    public const string Html = """
<!DOCTYPE html>
<html>
<head>
<meta charset="utf-8">
<style>
:root {
  --bg: #141517; --surface: #1c1e21; --surface2: #282b2f; --line: rgba(255,255,255,.09);
  --text: #e8e9eb; --muted: #a2a6ad; --dim: #81868e;
  --accent: #3b6fd4; --accent2: #4a7de0; --ok: #6fbf95; --err: #e5737d;
}
* { box-sizing: border-box; margin: 0; padding: 0; }
html, body { height: 100%; overflow: hidden; }
body { font: 14px/1.55 "Segoe UI Variable Text", "Segoe UI", system-ui, sans-serif; color: var(--text); background: var(--bg); -webkit-font-smoothing: antialiased; }
button { font: inherit; color: inherit; background: none; border: 0; cursor: pointer; }
.app { position: relative; height: 100%; display: flex; flex-direction: column; isolation: isolate; }
 
/* header */
.bar { border-bottom: 1px solid var(--line); display: flex; align-items: center; gap: 10px; padding: 14px 12px 12px 16px; user-select: none; }
.logo { width: 28px; height: 28px; border-radius: 7px; background: var(--accent); display: grid; place-items: center; flex: none; }
.logo svg { width: 18px; height: 18px; }
.title { flex: 1; min-width: 0; }
.title b { display: block; font-size: 15px; font-weight: 600; letter-spacing: .2px; }
.title span { display: flex; align-items: center; gap: 6px; font-size: 12px; color: var(--muted); }
.title select { display: block; margin-left: -4px; max-width: 100%; font: inherit; font-size: 12px; color: var(--muted); background: var(--bg); border: 0; border-radius: 5px; padding: 1px 2px; cursor: pointer; }
.title select:hover { color: var(--text); background: var(--surface2); }
.title select:disabled { opacity: .5; cursor: default; }
.icon { width: 32px; height: 32px; border-radius: 9px; display: grid; place-items: center; color: var(--muted); transition: background .15s, color .15s; }
.icon:hover { background: var(--surface2); color: var(--text); }
.icon:focus-visible, .title select:focus-visible, .primary:focus-visible, .chip:focus-visible, .hk:focus-visible { outline: 2px solid var(--accent2); outline-offset: 2px; }
.icon svg { width: 18px; height: 18px; }
 
/* conversation */
.log { flex: 1; overflow-y: auto; padding: 14px 16px; display: flex; flex-direction: column; gap: 16px; scroll-behavior: smooth; }
.log::-webkit-scrollbar { width: 8px; }
.log::-webkit-scrollbar-thumb { background: rgba(255,255,255,.09); border-radius: 8px; border: 2px solid var(--bg); }
.msg, .shot, .err { animation: rise .35s cubic-bezier(.2,.8,.2,1) both; }
@keyframes rise { from { opacity: 0; transform: translateY(8px) scale(.98); } }
.who { display: flex; align-items: center; gap: 7px; font-size: 12px; font-weight: 600; color: var(--muted); margin: 0 0 5px 2px; }
.badge { font-size: 11px; font-weight: 500; padding: 0 7px; border-radius: 5px; color: var(--muted); border: 1px solid var(--line); }
.bubble { white-space: pre-wrap; word-wrap: break-word; user-select: text; }
.ai .bubble { padding: 0 2px; }
.user { align-self: flex-end; max-width: 85%; }
.user .bubble { background: var(--surface2); padding: 8px 12px; border-radius: 10px; }
.tools { display: flex; gap: 4px; margin: 4px 0 0 2px; opacity: 0; transition: opacity .15s; }
.ai:hover .tools { opacity: 1; }
.tools button { font-size: 12px; color: var(--dim); padding: 2px 8px; border-radius: 6px; }
.tools button:hover { color: var(--text); background: var(--surface2); }
.shot { flex: none; border-radius: 10px; border: 1px solid var(--line); overflow: hidden; background: var(--surface); }
.shot img { display: block; width: 100%; max-height: 150px; object-fit: cover; object-position: top; cursor: zoom-in; transition: max-height .35s ease; }
.shot.big img { max-height: 400px; object-fit: contain; cursor: zoom-out; }
.cap { display: flex; align-items: center; gap: 8px; padding: 7px 11px; font-size: 12px; color: var(--muted); }
.cap time { margin-left: auto; color: var(--dim); }
.thinking .bubble { display: inline-flex; align-items: center; gap: 10px; color: var(--muted); }
.dots { display: inline-flex; gap: 4px; }
.dots i { width: 5px; height: 5px; border-radius: 50%; background: var(--muted); animation: bounce 1.1s infinite ease-in-out; }
.dots i:nth-child(2) { animation-delay: .15s; } .dots i:nth-child(3) { animation-delay: .3s; }
@keyframes bounce { 0%, 80%, 100% { transform: translateY(0); opacity: .4; } 40% { transform: translateY(-3px); opacity: 1; } }
.err { background: rgba(255,93,108,.09); border: 1px solid rgba(255,93,108,.3); color: #ffb3ba; padding: 10px 13px; border-radius: 8px; font-size: 13px; user-select: text; }
.note { font-size: 12px; color: var(--muted); border-left: 2px solid var(--accent); padding: 2px 0 2px 10px; }
.empty { margin: auto; text-align: center; padding: 20px; color: var(--muted); }
.empty .logo { width: 44px; height: 44px; border-radius: 10px; margin: 0 auto 18px; }
.empty .logo svg { width: 24px; height: 24px; }
.empty h2 { color: var(--text); font-size: 18px; font-weight: 600; margin-bottom: 6px; }
kbd { display: inline-block; font: 600 12px "Segoe UI", sans-serif; color: var(--text); background: var(--surface2); border: 1px solid var(--line); border-bottom-width: 2px; border-radius: 6px; padding: 1px 7px; margin: 0 2px; }
 
/* suggestions + composer */
.chips { display: flex; flex-wrap: wrap; gap: 6px; padding: 0 16px 10px; }
.chips:empty { display: none; }
.chip { font-size: 12.5px; padding: 5px 10px; border-radius: 7px; background: none; border: 1px solid var(--line); color: var(--muted); animation: rise .35s both; transition: color .15s, border-color .15s; }
.chip:hover { color: var(--text); border-color: var(--accent2); }
.foot { padding: 0 12px 10px; }
.composer { display: flex; align-items: flex-end; gap: 8px; background: var(--surface); border: 1px solid var(--line); border-radius: 10px; padding: 6px; transition: border-color .2s, box-shadow .2s; }
.composer:focus-within { border-color: var(--accent2); box-shadow: 0 0 0 4px rgba(74,125,224,.18); }
textarea { flex: 1; resize: none; border: 0; outline: 0; background: none; color: var(--text); font: inherit; max-height: 120px; padding: 6px 0; }
textarea::placeholder { color: var(--dim); }
.snap { width: 34px; height: 34px; border-radius: 7px; color: var(--muted); display: grid; place-items: center; flex: none; transition: background .15s, color .15s; }
.snap:hover { background: var(--surface2); color: var(--text); }
.snap[aria-pressed=true] { background: var(--accent); color: #fff; }
.snap:disabled { opacity: .4; cursor: default; background: none; }
.snap svg { width: 18px; height: 18px; }
.snap:focus-visible { outline: 2px solid var(--accent2); outline-offset: 2px; }
.send { width: 34px; height: 34px; border-radius: 7px; background: var(--accent); color: #fff; display: grid; place-items: center; flex: none; transition: background .15s, opacity .15s; }
.send:hover { background: var(--accent2); }
.send:disabled { opacity: .4; background: var(--surface2); cursor: default; }
.send svg { width: 16px; height: 16px; }
.meta { display: flex; gap: 14px; padding: 8px 6px 0; font-size: 11.5px; color: var(--dim); user-select: none; }
.meta b { color: var(--muted); font-weight: 600; font-variant-numeric: tabular-nums; }
.meta .right { margin-left: auto; }
 
/* settings */
.settings { position: absolute; inset: 0; background: var(--bg); display: flex; flex-direction: column; transform: translateX(100%); visibility: hidden; transition: transform .35s cubic-bezier(.2,.8,.2,1), visibility .35s; }
.settings.open { transform: none; visibility: visible; }
.shead { border-bottom: 1px solid var(--line); display: flex; align-items: center; gap: 8px; padding: 14px 12px 12px; font-size: 15px; font-weight: 600; user-select: none; }
.sbody { flex: 1; overflow-y: auto; padding: 14px 16px 16px; display: flex; flex-direction: column; gap: 10px; }
.banner { background: var(--surface); border: 1px solid var(--line); border-left: 3px solid var(--accent); border-radius: 8px; padding: 10px 13px; font-size: 13px; }
.card { background: var(--surface); border: 1px solid var(--line); border-radius: 10px; padding: 13px 14px; }
.card.row { display: flex; align-items: center; gap: 12px; }
.card.row > div { flex: 1; }
.label { display: flex; align-items: center; gap: 8px; font-weight: 600; font-size: 13.5px; }
.hint { font-size: 12px; color: var(--muted); margin-top: 2px; }
.hint a { color: #8fb1f0; text-decoration: none; }
.hint a:hover { text-decoration: underline; }
.pill { font-size: 11px; font-weight: 600; padding: 1px 8px; border-radius: 99px; }
.pill.ok { color: var(--ok); background: rgba(61,220,151,.12); }
.pill.no { color: var(--err); background: rgba(255,93,108,.12); }
.hk { width: 100%; margin-top: 10px; min-height: 42px; border-radius: 10px; background: var(--bg); border: 1px dashed rgba(255,255,255,.15); display: flex; align-items: center; justify-content: center; gap: 2px; transition: border-color .2s; }
.hk.listening { border-color: var(--accent2); border-style: solid; color: var(--muted); animation: pulse 1.4s infinite; }
@keyframes pulse { 50% { box-shadow: 0 0 0 4px rgba(74,125,224,.18); } }
.switch { position: relative; width: 44px; height: 26px; flex: none; }
.switch input { position: absolute; opacity: 0; width: 100%; height: 100%; margin: 0; cursor: pointer; z-index: 1; }
.switch span { position: absolute; inset: 0; border-radius: 99px; background: var(--surface2); border: 1px solid var(--line); transition: background .2s; }
.switch span::after { content: ""; position: absolute; top: 3px; left: 3px; width: 18px; height: 18px; border-radius: 50%; background: #fff; transition: transform .25s cubic-bezier(.2,.8,.2,1); }
.switch input:checked + span { background: var(--accent); }
.switch input:checked + span::after { transform: translateX(18px); }
.switch input:focus-visible + span { outline: 2px solid var(--accent2); outline-offset: 2px; }
input[type=password] { width: 100%; margin-top: 10px; background: var(--bg); border: 1px solid var(--line); border-radius: 10px; color: var(--text); font: inherit; padding: 9px 12px; outline: 0; }
input[type=password]:focus { border-color: var(--accent2); box-shadow: 0 0 0 4px rgba(74,125,224,.18); }
.serr { color: #ffb3ba; font-size: 13px; min-height: 1px; }
.primary { margin-top: 4px; height: 42px; border-radius: 8px; background: var(--accent); color: #fff; font-weight: 600; transition: background .15s; }
.primary:hover { background: var(--accent2); }
.ver { text-align: center; font-size: 11px; color: var(--dim); margin-top: 4px; }
.toast { position: absolute; left: 50%; bottom: 96px; transform: translate(-50%, 10px); background: var(--surface2); border: 1px solid var(--line); padding: 7px 14px; border-radius: 99px; font-size: 12.5px; opacity: 0; pointer-events: none; transition: opacity .25s, transform .25s; }
.toast.show { opacity: 1; transform: translate(-50%, 0); }
@media (prefers-reduced-motion: reduce) { *, *::before { animation: none !important; transition: none !important; } }
</style>
</head>
<body>
<div class="app">
  <header class="bar" id="bar">
    <div class="logo"><svg viewBox="0 0 24 24"><path fill="#fff" d="M12 2.5c.7 5.2 4.3 8.8 9.5 9.5-5.2.7-8.8 4.3-9.5 9.5-.7-5.2-4.3-8.8-9.5-9.5 5.2-.7 8.8-4.3 9.5-9.5z"/></svg></div>
    <div class="title"><b>ScreenChat</b><select id="model" aria-label="AI model"></select></div>
    <button class="icon" id="gear" title="Settings" aria-label="Settings"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z"/></svg></button>
    <button class="icon" id="close" title="Hide (Esc)" aria-label="Hide"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><path d="M6 6l12 12M18 6L6 18"/></svg></button>
  </header>
 
  <main class="log" id="log" aria-live="polite">
    <div class="empty" id="empty">
      <div class="logo"><svg viewBox="0 0 24 24"><path fill="#fff" d="M12 2.5c.7 5.2 4.3 8.8 9.5 9.5-5.2.7-8.8 4.3-9.5 9.5-.7-5.2-4.3-8.8-9.5-9.5 5.2-.7 8.8-4.3 9.5-9.5z"/></svg></div>
      <h2>Ready when you are</h2>
      <p>Press <span id="hkhint"></span> anywhere to capture your screen and ask about it.</p>
    </div>
  </main>
 
  <div class="chips" id="chips"></div>
  <footer class="foot">
    <div class="composer">
      <button class="snap" id="snap" title="New screenshot (sends what you typed with it)" aria-label="Take a new screenshot"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M4 8h3l2-3h6l2 3h3v11H4z"/><circle cx="12" cy="13" r="3.5"/></svg></button>
      <button class="snap" id="control" aria-pressed="false" title="Let Claude use your mouse and keyboard in this chat" aria-label="Screen control"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M5 3l14 8-6 1.8L10 19z"/></svg></button>
      <textarea id="q" rows="1" placeholder="Ask about your screen…" aria-label="Your question"></textarea>
      <button class="send" id="send" aria-label="Send"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M12 19V5M5 12l7-7 7 7"/></svg></button>
    </div>
    <div class="meta"><span>This chat <b id="cc">$0.000</b></span><span>All time <b id="ct">$0.000</b></span><span class="right">Esc to hide</span></div>
  </footer>
 
  <section class="settings" id="settings" aria-label="Settings">
    <header class="shead" id="shead">
      <button class="icon" id="back" aria-label="Back"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M15 18l-6-6 6-6"/></svg></button>
      Settings
    </header>
    <div class="sbody">
      <div class="banner" id="welcome" hidden>Paste your Anthropic API key below to get started. You only do this once.</div>
      <div class="card">
        <div class="label">Hotkey</div>
        <div class="hint">Click the box, then press your shortcut (with Ctrl, Alt or Shift)</div>
        <button class="hk" id="hk" aria-label="Hotkey"></button>
      </div>
      <div class="card row">
        <div><div class="label">Start with Windows</div><div class="hint">Wait quietly in the tray after you sign in</div></div>
        <label class="switch"><input type="checkbox" id="startup" aria-label="Start with Windows"><span></span></label>
      </div>
      <div class="card">
        <div class="label">API key <span class="pill" id="keystate"></span></div>
        <input type="password" id="key" placeholder="Paste a new key to replace it" autocomplete="off" spellcheck="false" aria-label="API key">
        <div class="hint">Stays on this PC. <a href="#" id="console">Get a key at platform.claude.com →</a></div>
      </div>
      <div class="serr" id="serr" role="alert"></div>
      <button class="primary" id="save">Save</button>
      <div class="ver">ScreenChat 1.3</div>
    </div>
  </section>
  <div class="toast" id="toast" role="status"></div>
</div>
 
<script>
const $ = id => document.getElementById(id);
const post = m => window.chrome.webview.postMessage(m);
const log = $('log'), q = $('q'), send = $('send'), panel = $('settings');
const CHIPS = ['Explain this', 'Summarize it', 'What should I do next?', 'Is anything wrong here?'];
let busy = false, thinking = null, asked = false, current = '', chosen = null;
 
function el(tag, cls, text) { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; }
function add(node) { $('empty')?.remove(); log.append(node); log.scrollTop = log.scrollHeight; return node; }
function kbds(parts) { const f = document.createDocumentFragment(); parts.forEach(p => f.append(el('kbd', null, p.replace(/^D(\d)$/, '$1')))); return f; }
 
function addShot(src) {
  const c = el('div', 'shot'), img = new Image(), cap = el('div', 'cap');
  img.src = src; img.alt = 'Your screenshot';
  img.addEventListener('click', () => c.classList.toggle('big'));
  cap.append(el('span', null, 'Screen captured'), el('time', null, new Date().toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' })));
  c.append(img, cap); add(c);
}
function addUser(text) { const r = el('div', 'msg user'); r.append(el('div', 'bubble', text)); add(r); }
function addAi(text, opus) {
  const r = el('div', 'msg ai'), who = el('div', 'who'), b = el('div', 'bubble'), tools = el('div', 'tools'), copy = el('button', null, 'Copy');
  who.append(el('span', null, 'Claude'));
  if (opus) who.append(el('span', 'badge', 'Opus assisted'));
  copy.addEventListener('click', () => { copyText(text); copy.textContent = 'Copied'; setTimeout(() => copy.textContent = 'Copy', 1400); });
  tools.append(copy); r.append(who, b, tools); add(r);
  // Reveal the answer word by word, about one second total.
  const words = text.split(/(\s+)/), step = Math.max(1, Math.ceil(words.length / 60)); let i = 0;
  (function tick() { b.textContent = words.slice(0, i += step).join(''); log.scrollTop = log.scrollHeight; if (i < words.length) requestAnimationFrame(tick); })();
}
function copyText(t) {
  const a = el('textarea'); a.value = t; document.body.append(a); a.select(); document.execCommand('copy'); a.remove();
}
function setBusy(v) {
  busy = v; send.disabled = $('snap').disabled = $('control').disabled = $('model').disabled = v;
  thinking?.remove(); thinking = null;
  if (v) {
    thinking = el('div', 'msg ai thinking'); const b = el('div', 'bubble'), d = el('span', 'dots');
    d.innerHTML = '<i></i><i></i><i></i>'; b.append(d, el('span', null, asked ? 'Thinking…' : 'Looking at your screen…'));
    thinking.append(b); add(thinking);
  }
}
function showChips() {
  const box = $('chips'); box.replaceChildren();
  if (!asked) CHIPS.forEach((t, i) => { const c = el('button', 'chip', t); c.style.animationDelay = i * 60 + 'ms'; c.addEventListener('click', () => ask(t)); box.append(c); });
}
function ask(text) {
  text = text.trim(); if (busy || !text) return;
  asked = true; $('chips').replaceChildren(); addUser(text);
  q.value = ''; grow(); post({ type: 'ask', text });
}
function grow() { q.style.height = 'auto'; q.style.height = q.scrollHeight + 'px'; }
function toast(t) { const e = $('toast'); e.textContent = t; e.classList.add('show'); setTimeout(() => e.classList.remove('show'), 1800); }
 
q.addEventListener('input', grow);
q.addEventListener('keydown', e => { if (e.key === 'Enter' && !e.shiftKey) { e.preventDefault(); ask(q.value); } });
send.addEventListener('click', () => ask(q.value));
// New screenshot: whatever is typed in the box goes along with it as the question.
$('snap').addEventListener('click', () => {
  if (busy) return;
  const text = q.value.trim();
  asked = true; $('chips').replaceChildren();
  if (text) addUser(text);
  q.value = ''; grow(); post({ type: 'snap', text });
});
$('model').addEventListener('change', e => { post({ type: 'model', id: e.target.value }); e.target.title = e.target.selectedOptions[0].title; q.focus(); });
$('control').addEventListener('click', e => { post({ type: 'control', on: e.currentTarget.getAttribute('aria-pressed') !== 'true' }); q.focus(); });
$('close').addEventListener('click', () => post({ type: 'hide' }));
$('gear').addEventListener('click', () => post({ type: 'settings' }));
$('back').addEventListener('click', () => { panel.classList.remove('open'); q.focus(); });
$('console').addEventListener('click', e => { e.preventDefault(); post({ type: 'console' }); });
for (const h of [$('bar'), $('shead')]) h.addEventListener('mousedown', e => { if (e.button === 0 && !e.target.closest('button, select')) post({ type: 'drag' }); });
document.addEventListener('keydown', e => {
  if (e.key !== 'Escape') return;
  if (panel.classList.contains('open')) { panel.classList.remove('open'); q.focus(); } else post({ type: 'hide' });
});
 
// Hotkey picker: names match the C# Keys enum, so "Control, Shift, Space" parses straight into it.
const NAMED = { Space: 'Space', ArrowUp: 'Up', ArrowDown: 'Down', ArrowLeft: 'Left', ArrowRight: 'Right', Insert: 'Insert', Delete: 'Delete', Home: 'Home', End: 'End', PageUp: 'PageUp', PageDown: 'PageDown', Backquote: 'Oemtilde' };
const keyName = c => /^Key[A-Z]$/.test(c) ? c.slice(3) : /^Digit\d$/.test(c) ? 'D' + c.slice(5) : /^F\d\d?$/.test(c) ? c : /^Numpad\d$/.test(c) ? 'NumPad' + c.slice(6) : NAMED[c];
const hk = $('hk');
function showHk() { hk.replaceChildren(chosen ? kbds([chosen.ctrl && 'Ctrl', chosen.alt && 'Alt', chosen.shift && 'Shift', chosen.key].filter(Boolean)) : kbds(current.split('+'))); }
hk.addEventListener('focus', () => { post({ type: 'capture', on: true }); hk.classList.add('listening'); hk.textContent = 'Press your shortcut…'; });
hk.addEventListener('blur', () => { post({ type: 'capture', on: false }); hk.classList.remove('listening'); showHk(); });
hk.addEventListener('keydown', e => {
  e.preventDefault(); e.stopPropagation();
  if (e.key === 'Escape') return hk.blur();
  const k = keyName(e.code);
  if (!k || !(e.ctrlKey || e.altKey || e.shiftKey)) return;
  chosen = { ctrl: e.ctrlKey, alt: e.altKey, shift: e.shiftKey, key: k }; hk.blur();
});
$('save').addEventListener('click', () => {
  $('serr').textContent = '';
  post({ type: 'save', startup: $('startup').checked, key: $('key').value,
         hotkey: chosen && [chosen.ctrl && 'Control', chosen.alt && 'Alt', chosen.shift && 'Shift', chosen.key].filter(Boolean).join(', ') });
});
 
window.chrome.webview.addEventListener('message', ({ data: m }) => {
  switch (m.type) {
    case 'reset': log.replaceChildren(); $('chips').replaceChildren(); asked = false; $('control').setAttribute('aria-pressed', false); panel.classList.remove('open'); break;
    case 'shot': addShot(m.src); break;
    case 'busy': setBusy(m.value); break;
    case 'assistant': addAi(m.text, m.opus); showChips(); break;
    case 'error': add(el('div', 'err', m.text)); break;
    case 'control': $('control').setAttribute('aria-pressed', m.on); add(el('div', 'note', m.text)); break;
    case 'models': {
      const box = $('model');
      box.replaceChildren(...m.list.map(x => { const o = el('option', null, x.name); o.value = x.id; o.title = x.price; return o; }));
      box.value = m.selected; box.title = box.selectedOptions[0].title;
      break;
    }
    case 'cost': $('cc').textContent = m.chat; $('ct').textContent = m.total; break;
    case 'focus': if (!panel.classList.contains('open')) q.focus(); break;
    case 'hotkey': current = m.text; $('hkhint')?.replaceChildren(kbds(current.split('+'))); break;
    case 'settings':
      chosen = null; current = m.hotkey; showHk();
      $('startup').checked = m.startup; $('key').value = ''; $('serr').textContent = '';
      $('keystate').textContent = m.hasKey ? 'Saved' : 'Not set'; $('keystate').className = 'pill ' + (m.hasKey ? 'ok' : 'no');
      $('welcome').hidden = !m.welcome;
      panel.classList.add('open'); if (m.welcome) $('key').focus();
      break;
    case 'settings-error': $('serr').textContent = m.text; break;
    case 'saved': panel.classList.remove('open'); toast('Settings saved'); q.focus(); break;
  }
});
post({ type: 'ready' });
</script>
</body>
</html>
""";
}
