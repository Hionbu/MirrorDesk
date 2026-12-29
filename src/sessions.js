// Shared by the offline page, the Windows host and Node tests.
(function (root) {
  'use strict';

  // Each open() owns its own callbacks and returns a synchronous close function.
  // A source may deliver its first frame immediately or asynchronously.
  class SessionHub {
    #source;
    #sessions = new Map();
    #selected = null;
    #lease = null;
    #next = 1;
    #listeners = new Set();

    constructor(source) { this.#source = source; }

    subscribe(listener) {
      this.#listeners.add(listener);
      return () => this.#listeners.delete(listener);
    }
    #changed(frameId = null) { for (const listener of this.#listeners) listener(frameId); }

    #get(id) {
      const s = this.#sessions.get(id);
      if (!s) throw new RangeError('Unknown session');
      return s;
    }
    get selected() { return this.#selected; }
    get active() { return this.#lease?.id ?? null; }
    read(id) {
      const { close, ...snapshot } = this.#get(id);
      return Object.freeze(snapshot);
    }
    list() { return Array.from(this.#sessions.keys(), id => this.read(id)); }

    add(name) {
      if (typeof name !== 'string' || !name.trim()) throw new TypeError('Missing name');
      const id = this.#next++;
      this.#sessions.set(id, {id, name: name.trim(), state: 'offline',
        epoch: 0, frame: null, close: null, frames: 0, reason: '未连接'});
      this.#selected ??= id;
      this.#changed();
      return id;
    }
    select(id) {
      this.#get(id);
      if (id === this.#selected) return;
      this.#lease = null;
      this.#selected = id;
      this.#changed();
    }
    connect(id) {
      const s = this.#get(id);
      if (s.state !== 'offline') return false;
      const epoch = ++s.epoch;
      const current = () => s.epoch === epoch && s.state !== 'offline';
      s.state = 'connecting';
      s.reason = '';
      this.#changed();
      if (!current()) return false;
      try {
        const close = this.#source.open({id, epoch}, {
          frame: frame => {
            if (!current() || !frame) return;
            s.frame = frame;
            s.frames++;
            s.state = 'online';
            this.#changed(s.frames === 1 ? null : id);
          },
          lost: () => { if (current()) this.disconnect(id, '信号中断'); }
        });
        if (typeof close !== 'function') throw new TypeError('Missing source cleanup');
        if (current()) s.close = close;
        else close();
      } catch {
        if (current()) this.disconnect(id, '连接失败');
        return false;
      }
      return current();
    }
    disconnect(id, reason = '已断开') {
      const s = this.#get(id);
      if (s.state === 'offline') return;
      if (this.active === id) this.#lease = null;
      const close = s.close;
      Object.assign(s, {state: 'offline', close: null, frame: null, frames: 0, reason});
      // Invalidate callbacks and control before releasing a possibly reentrant source.
      try { close?.(); } catch { s.reason = '关闭异常'; }
      this.#changed();
    }
    remove(id) {
      this.disconnect(id);
      this.#sessions.delete(id);
      if (this.#selected === id) this.#selected = null;
      this.#changed();
    }

    // A preview lease has no device transport. Every new activation needs a fresh gesture.
    startPreview(id, epoch, checks) {
      const s = this.#get(id);
      if (this.#lease || id !== this.selected || s.state !== 'online' ||
          epoch !== s.epoch || checks?.mockPair !== true || checks?.mockAssist !== true)
        return null;
      const lease = Object.freeze({id, epoch});
      this.#lease = lease;
      this.#changed();
      return lease;
    }
    accepts(lease) { return !!lease && lease === this.#lease; }
    stop() {
      if (!this.#lease) return;
      this.#lease = null;
      this.#changed();
    }
  }

  // Map only the visible picture, excluding letterboxing. Coordinates are normalized.
  function project(rect, aspect, x, y) {
    const {left, top, width, height} = rect;
    if (![left, top, width, height, aspect, x, y].every(Number.isFinite) ||
        Math.min(width, height, aspect) <= 0) return null;
    const w = Math.min(width, height * aspect), h = Math.min(height, width / aspect);
    const u = (x - left - (width - w) / 2) / w;
    const v = (y - top - (height - h) / 2) / h;
    return u >= 0 && v >= 0 && u <= 1 && v <= 1 ? {x: u, y: v} : null;
  }

  // Only inert visual feedback for a small set of navigation keys.
  function navigate(point, key) {
    const delta = {ArrowUp:[0,-1], ArrowDown:[0,1], ArrowLeft:[-1,0],
      ArrowRight:[1,0], Enter:[0,0]}[key];
    if (!Array.isArray(delta)) return null;
    const limit = n => Math.min(1, Math.max(0, n));
    return { x: limit(point.x + delta[0] / 40), y: limit(point.y + delta[1] / 84) };
  }
  const api = {SessionHub, project, navigate};
  if (typeof module === 'object') module.exports = api;
  else root.MirrorCore = api;
})(globalThis);
