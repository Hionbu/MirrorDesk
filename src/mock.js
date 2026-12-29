(function (root) {
  'use strict';
  class MockSource {
    open({id, epoch}, {frame}) {
      // First preview is populated on load. Reconnection has a cancellable delay.
      let interval;
      const tick = () => {
        const now = new Date();
        frame(Object.freeze({scene: (id - 1) % 3,
          time: now.toTimeString().slice(0, 5),
          date: (now.getMonth()+1) + '月' + now.getDate() + '日  星期' + '日一二三四五六'[now.getDay()]
        }));
      };
      const ready = () => { tick(); interval = setInterval(tick, 1000); };
      let timer;
      if (epoch === 1 && id <= 3) ready();
      else timer = setTimeout(ready, 850);
      return () => {clearTimeout(timer); clearInterval(interval);};
    }
  }
  root.MockSource = MockSource;
})(globalThis);
