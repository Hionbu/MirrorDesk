(function () {
  'use strict';
  const $ = id => document.getElementById(id);
  const {icon, phone} = Art;
  const {SessionHub, project, navigate} = MirrorCore;
  const hub = new SessionHub(new MockSource());
  const host = window.chrome?.webview;
  const number = id => String(id).padStart(2, '0');
  const title = s => number(s.id) + ' · ' + s.name;
  const rowState = {offline:'离线', online:'已连接', connecting:'连接中'};
  const cards = new Map();
  let focus = false, lease = null, pending = null, pinned = null, popup = null;
  let position = {x:.5, y:.5}, held = null, raf = 0, toastTimer, pinVersion = 0;
  document.querySelectorAll('[data-icon]').forEach(el =>
    el.insertAdjacentHTML('afterbegin',icon(el.dataset.icon)));

  function notice(text) {
    $('toast').textContent = text;
    $('toast').hidden = false;
    clearTimeout(toastTimer);
    toastTimer = setTimeout(() => { $('toast').hidden = true; }, 3200);
  }
  function updateClock(el, frame) {
    const time = el.querySelector('.time'), date = el.querySelector('.date');
    if (time.textContent !== frame.time) time.textContent = frame.time;
    if (date.textContent !== frame.date) date.textContent = frame.date;
  }
  function unpin() {
    pinVersion++;
    if (host && pinned !== null) host.postMessage('unpin');
    pinned = null;
    const old = popup;
    popup = null;
    old?.close();
  }
  function choose(id, single = focus) {
    if (id !== hub.selected || focus !== single) {
      hub.stop();
      unpin();
    }
    focus = single;
    hub.select(id);
    render();
  }
  async function togglePin(id) {
    hub.stop();
    if (pinned === id) { unpin(); render(); return; }
    choose(id, host ? true : focus);
    unpin();
    const s = hub.read(id);
    if (s.state !== 'online') return;
    if (host) {
      pinned = id;
      host.postMessage('pin');
      render();
      return;
    }
    if (!window.documentPictureInPicture) {
      notice('当前浏览器不支持画中画置顶，请使用支持此功能的桌面浏览器。');
      return;
    }
    const version = ++pinVersion;
    const timer = setTimeout(() => {
      if (version === pinVersion && pinned === null) {
        pinVersion++;
        notice('未收到画中画窗口确认，置顶已取消。');
      }
    }, 3000);
    try {
      const win = await window.documentPictureInPicture.requestWindow({width:312,height:605});
      if (version !== pinVersion || !cards.has(id) || hub.read(id).epoch !== s.epoch ||
          hub.read(id).state !== 'online' || hub.active) { win.close(); return; }
      popup = win;
      pinned = id;
      win.addEventListener('pagehide', () => {
        if (win === popup) {popup = null; pinned = null; render();}
      });
      const link = win.document.createElement('link');
      link.rel = 'stylesheet';
      link.href = document.querySelector('link[rel=stylesheet]').href;
      win.document.head.append(link);
      const body = win.document.body;
      body.className = 'float';
      body.innerHTML = '<strong></strong>'+phone(s.frame.scene,'float')+'<small>模拟画面 · 只读</small>';
      body.firstChild.textContent = title(s);
      render();
    } catch {
      if (version === pinVersion) {unpin(); render(); notice('置顶未成功，请检查画中画支持和窗口权限。');}
    } finally {
      clearTimeout(timer);
    }
  }
  function action(el, cmd, glyph, text, label=text) {
    const key = cmd+glyph+text+label;
    if (el.dataset.key === key) return;
    el.dataset.key = key;
    el.dataset.action = cmd;
    el.title = label;
    el.setAttribute('aria-label',label);
    el.innerHTML = icon(glyph)+text;
  }
  function createCard(s) {
    const el = document.createElement('article');
    el.dataset.id = s.id;
    el.innerHTML = '<div class="head"><span class="badge"></span><span class="name"></span><span class="state"></span></div>'+
      '<div class="stage" tabindex="0" role="button"></div>'+
      '<div class="foot"><button></button><button></button><button></button></div>';
    el.querySelector('.badge').textContent = number(s.id);
    el.querySelector('.name').textContent = s.name;
    const stage = el.querySelector('.stage');
    const [expand, pin, power] = el.querySelectorAll('.foot button');
    const row = document.createElement('button');
    row.innerHTML = el.querySelector('.head').innerHTML;
    row.onclick = () => choose(s.id);
    el.onclick = event => {
      const cmd = event.target.closest('button')?.dataset.action;
      switch (cmd) {
        case 'expand': choose(s.id,!focus); break;
        case 'pin': togglePin(s.id); break;
        case 'disconnect': hub.disconnect(s.id); break;
        case 'connect': hub.connect(s.id); break;
        case 'remove':
          hub.remove(s.id);
          el.remove();
          row.remove();
          cards.delete(s.id);
          if (focus && !hub.selected) focus = false;
          render();
          break;
        default: choose(s.id);
      }
    };
    stage.ondblclick = event => {
      if (!hub.active && !event.target.closest('button')) choose(s.id,!focus);
    };
    stage.onkeydown = event => {
      if (event.target === stage && !hub.active && ['Enter',' '].includes(event.key)) {
        event.preventDefault();
        choose(s.id);
      }
    };
    $('cards').append(el);
    $('switcher').append(row);
    const card = {el,stage,expand,pin,power,row};
    cards.set(s.id,card);
    return card;
  }

  function drawStage(c, s) {
    const stage = c.stage;
    if (c.state !== s.state) {
      c.state = s.state;
      if (s.state === 'online') {
        stage.innerHTML = phone(s.frame.scene,'card'+s.id);
        bindPointer(stage.querySelector('.display'),s.id);
      } else {
        const wait = s.state === 'connecting';
        stage.innerHTML = '<div class="ghost">'+icon(wait?'refresh':'broken')+'<span></span>'+
          (wait?'':'<button class="outline" data-action="connect">'+icon('refresh')+'重新连接</button>')+'</div>';
        stage.querySelector('span').textContent = wait ? '正在连接…' : s.reason;
      }
    }
    if (s.frame) updateClock(stage,s.frame);
    if (pinned === s.id && popup && !popup.closed && s.frame) updateClock(popup.document,s.frame);
  }

  function render() {
    const all = hub.list(), selected = all.find(s=>s.id === hub.selected);
    if (lease && !hub.accepts(lease)) {
      lease = null;
      cancelAnimationFrame(raf);
      raf = 0;
      held = null;
      document.querySelector('.cursor.down')?.classList.remove('down');
    }
    if (pinned !== null && (pinned !== selected?.id || selected.state !== 'online')) unpin();
    const online = all.filter(s=>s.state === 'online').length;
    $('count').textContent = online+' / '+all.length+' 在线';
    $('count').classList.toggle('none',!online);
    $('empty').hidden = !!all.length;
    document.body.classList.toggle('focus',focus);
    $('grid').setAttribute('aria-pressed',!focus);
    $('single').setAttribute('aria-pressed',focus);
    $('single').disabled = !selected;
    $('switcher').hidden = !focus;
    for (const s of all) {
      const c = cards.get(s.id) || createCard(s);
      const chosen = s.id === hub.selected, live = s.state === 'online', pin = pinned === s.id;
      c.el.hidden = focus && !chosen;
      c.el.className = 'card '+s.state+(chosen?' selected':'')+(hub.active===s.id?' controlling':'');
      c.row.className = 'row '+s.state;
      c.row.setAttribute('aria-pressed',chosen);
      c.stage.setAttribute('aria-pressed',chosen);
      c.stage.setAttribute('aria-label','选择 '+title(s)+'，'+rowState[s.state]);
      for (const el of [c.el,c.row]) el.querySelector('.state').textContent = rowState[s.state];
      drawStage(c,s);
      action(c.expand,'expand',focus?'shrink':'expand',focus?'还原':'放大');
      c.pin.disabled = !live;
      c.pin.classList.toggle('pinned',pin);
      action(c.pin,'pin','pin',pin?'取消置顶':'置顶');
      c.power.className = 'unplug';
      if (s.state === 'offline') action(c.power,'remove','close','','移除模拟设备');
      else action(c.power,'disconnect','power','',live?'模拟断开':'取消连接');
    }
    $('target').textContent = selected ? title(selected) : '未选择设备';
    $('mode').className = 'statusLine'+(hub.active?' live':'');
    $('mode').textContent = hub.active?'模拟控制中':'仅查看';
    $('hint').textContent = hub.active ? '鼠标或方向键移动 · 单击或 Enter 点按 · 失焦即停止' :
      !selected ? '请选择一台设备' : selected.state !== 'online' ? '需要先连接所选设备' :
      '每次仅控制选中的一台设备';
    $('start').hidden = !!hub.active;
    $('start').disabled = selected?.state !== 'online';
    $('stop').hidden = !hub.active;
  }

  function paint() {
    raf = 0;
    if (!hub.accepts(lease)) return;
    const cursor = cards.get(lease.id).stage.querySelector('.cursor');
    cursor.style.left = position.x*100+'%';
    cursor.style.top = position.y*100+'%';
    cursor.classList.toggle('down',held !== null);
  }
  function move(point) {
    if (!point) return;
    position = point;
    if (!raf) raf = requestAnimationFrame(paint);
  }
  function bindPointer(display,id) {
    function sample(e) {
      if (!e.isTrusted || !e.isPrimary || !hub.accepts(lease) || lease.id !== id) return;
      const r = display.getBoundingClientRect();
      return project(r,r.width/r.height,e.clientX,e.clientY);
    }
    display.onpointermove = e => move(sample(e));
    display.onpointerdown = e => {
      const point = sample(e);
      if (!point || e.button !== 0 || held !== null) return;
      e.preventDefault();
      display.setPointerCapture(e.pointerId);
      held = e.pointerId;
      move(point);
    };
    display.onpointerup = e => {
      if (e.pointerId !== held || hub.active !== id) return;
      held = null;
      move(sample(e) || position);
    };
    display.onpointercancel = display.onlostpointercapture = e => {
      if (held === e.pointerId && hub.active === id) hub.stop();
    };
  }

  $('grid').onclick = () => { if (hub.selected) choose(hub.selected,false); };
  $('single').onclick = () => choose(hub.selected,true);
  $('help').onclick = () => { hub.stop(); $('guide').showModal(); };
  $('add').onclick = () => {
    const id = hub.add('iPhone 模拟机');
    choose(id);
    hub.connect(id);
    cards.get(id).el.scrollIntoView({block:'nearest'});
  };
  document.querySelectorAll('[data-close]').forEach(b=>b.onclick=()=>b.closest('dialog').close());
  $('start').onclick = event => {
    if (!event.isTrusted || !hub.selected) return;
    const s = hub.read(hub.selected);
    if (s.state !== 'online') return;
    if (!host) {unpin(); render();}
    pending = {id:s.id,epoch:s.epoch};
    $('pair').checked = $('assist').checked = false;
    $('enable').disabled = true;
    $('confirmName').textContent = '目标设备　'+title(s);
    $('confirm').showModal();
  };
  $('confirm').onchange = () => { $('enable').disabled = !($('pair').checked && $('assist').checked); };
  $('enable').onclick = e => {
    if (!e.isTrusted || !pending || !document.hasFocus() || document.hidden) return;
    const {id, epoch} = pending;
    pending = null;
    $('confirm').close();
    lease = hub.startPreview(id,epoch,{mockPair:$('pair').checked,mockAssist:$('assist').checked});
    if (!lease) return notice('设备状态已改变，请重新选择。');
    position = {x:.5,y:.5};
    cards.get(id).stage.focus({preventScroll:true});
    cards.get(id).stage.scrollIntoView({block:'nearest'});
    paint();
  };
  $('stop').onclick = () => hub.stop();
  window.addEventListener('keydown',e=>{
    if (!e.isTrusted || !hub.active) return;
    if (e.key === 'Escape') { e.preventDefault(); hub.stop(); return; }
    if (e.key === 'Tab') { hub.stop(); return; }
    if (e.altKey || e.metaKey || e.ctrlKey || e.shiftKey || e.isComposing) return;
    if (e.target.closest('button')) return;
    const next = navigate(position,e.key);
    if (!next) return;
    e.preventDefault();
    if (held !== null && held !== 'Enter') return;
    if (e.key === 'Enter') held = 'Enter';
    move(next);
  },true);
  window.addEventListener('keyup',e=>{
    if (e.key === 'Enter' && held === 'Enter') { held = null; move(position); }
  });
  function suspend() {
    hub.stop();
    pending = null;
    if ($('confirm').open) $('confirm').close();
  }
  window.addEventListener('blur',suspend);
  window.addEventListener('pagehide',()=>{suspend(); unpin();});
  document.addEventListener('visibilitychange',()=>{if(document.hidden) suspend();});
  host?.addEventListener('message',e=>{ if (e.data==='deactivated') suspend(); });

  ['iPhone 15 Pro','iPhone 14','iPhone 13 Pro','iPhone 12'].forEach((name,i)=>{
    const id = hub.add(name);
    if (i!==3) hub.connect(id);
  });
  // Updating a running feed must not rebuild any other card or steal keyboard focus.
  hub.subscribe(frameId => {
    if (frameId && cards.has(frameId)) drawStage(cards.get(frameId),hub.read(frameId));
    else render();
  });
  render();
})();
