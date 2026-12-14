'use strict';

// ============================================================ Hỏi đáp với Trợ lý AI MES
var AI_ROLE_RANK = { viewer: 0, office: 1, supervisor: 2, engineer: 3, admin: 4 };
var _aiChat = null;

function aiChatCanUse() {
  var u = state.user;
  if (!u || Number(sysv('agentChatDailyTokens')) <= 0) return false;
  var minStr = String(sysv('agentChatMinRole') || 'Supervisor').trim().toLowerCase();
  var minRank = AI_ROLE_RANK[minStr] !== undefined ? AI_ROLE_RANK[minStr] : 2;
  var uRank = AI_ROLE_RANK[String(u.role).toLowerCase()] !== undefined ? AI_ROLE_RANK[String(u.role).toLowerCase()] : -1;
  return uRank >= minRank;
}

function aiChatPageCtx() {
  var h0 = String(location.hash || '#overview');
  var parts = h0.replace(/^#/, '').split('?'), id = parts[0] || '', params = {};
  (parts[1] || '').split('&').forEach(function (kv) {
    var a = kv.split('=');
    if (a[0]) params[decodeURIComponent(a[0])] = decodeURIComponent(a[1] || '');
  });
  var mVal = id === 'machine' ? params.id : params.machine;
  var ctx = h0;
  if (mVal) {
    var ms = (state.lookups && state.lookups.machines) || [];
    var m = ms.filter(function (x) { return String(x.id) === String(mVal); })[0];
    if (m && m.name && ctx.indexOf(m.name) < 0) ctx += ' (' + m.name + ')';
  }
  return ctx.slice(0, 200);
}

function aiChatInline(parent, text) {
  var s = String(text || ''), pos = 0;
  while (pos < s.length) {
    var a = s.indexOf('**', pos);
    if (a < 0) { parent.appendChild(document.createTextNode(s.slice(pos))); break; }
    var b = s.indexOf('**', a + 2);
    if (b < 0) { parent.appendChild(document.createTextNode(s.slice(pos))); break; }
    if (a > pos) parent.appendChild(document.createTextNode(s.slice(pos, a)));
    parent.appendChild(h('strong', { text: s.slice(a + 2, b) }));
    pos = b + 2;
  }
}

function aiChatRenderAnswer(box, text) {
  clear(box);
  var lines = String(text || '').replace(/\r\n?/g, '\n').split('\n'), ul = null;
  lines.forEach(function (line) {
    var m = /^\s*[-*•]\s+(.*)$/.exec(line);
    if (m) {
      if (!ul) { ul = h('ul', { class: 'aichat-ul' }); box.appendChild(ul); }
      var li = h('li');
      aiChatInline(li, m[1]);
      ul.appendChild(li);
      return;
    }
    ul = null;
    if (!line.trim()) { box.appendChild(h('div', { class: 'aichat-gap' })); return; }
    var row = h('div', { class: 'aichat-line' });
    aiChatInline(row, line);
    box.appendChild(row);
  });
}

function aiChatStop() {
  if (!_aiChat) return;
  _aiChat.stop();
  _aiChat = null;
}

function aiChatInit(shellEl) {
  aiChatStop();
  if (!shellEl || !aiChatCanUse()) return;

  var storeKey = 'mes.aichat.tid.' + ((state.user && state.user.userName) || '');
  function loadTid() { try { return sessionStorage.getItem(storeKey) || ''; } catch (e) { return ''; } }
  function saveTid(v) {
    try { if (v) sessionStorage.setItem(storeKey, v); else sessionStorage.removeItem(storeKey); } catch (e) { }
  }

  var S = {
    open: false,
    threadsOpen: false,
    tid: loadTid(),
    items: [],
    threads: null,
    workerRunning: true,
    installed: true,
    enabled: true,
    usedToday: null,
    limitToday: null,
    sending: false,
    timer: null,
    seq: 0
  };

  var quotaEl = h('span', { class: 'aichat-quota' });
  var histBtn = h('button', { type: 'button', class: 'aichat-hbtn', title: 'Các cuộc hỏi trước', 'aria-label': 'Các cuộc hỏi trước', onclick: function () { toggleThreads(); } }, tiIcon('history'));
  var newBtn = h('button', { type: 'button', class: 'aichat-hbtn aichat-new', title: 'Cuộc mới', 'aria-label': 'Cuộc mới', onclick: function () { newThread(); } }, [tiIcon('plus'), h('span', { text: 'Cuộc mới' })]);
  var closeBtn = h('button', { type: 'button', class: 'aichat-hbtn', title: 'Đóng', 'aria-label': 'Đóng', onclick: function () { setOpen(false); } }, tiIcon('x'));
  var headEl = h('div', { class: 'aichat-head' }, [
    h('span', { class: 'aichat-title' }, [tiIcon('message-chatbot'), h('span', { text: 'Trợ lý AI' })]),
    quotaEl,
    h('div', { class: 'aichat-acts' }, [histBtn, newBtn, closeBtn])
  ]);

  var warnEl = h('div', { class: 'aichat-warn', style: 'display:none' });
  var threadsEl = h('div', { class: 'aichat-threads', style: 'display:none' });
  var msgsEl = h('div', { class: 'aichat-msgs' });
  var inputEl = h('textarea', { class: 'aichat-in', rows: 2, maxlength: 2000, placeholder: 'Hỏi về máy, OEE, dừng máy…' });
  var sendBtn = h('button', { type: 'button', class: 'btn primary aichat-send', title: 'Gửi câu hỏi', onclick: function () { sendQuestion(); } }, [tiIcon('send'), h('span', { text: 'Gửi' })]);
  var footEl = h('div', { class: 'aichat-foot' }, [inputEl, sendBtn]);

  var panel = h('div', { class: 'aichat-panel', role: 'dialog', 'aria-label': 'Hỏi đáp Trợ lý AI' }, [headEl, warnEl, threadsEl, msgsEl, footEl]);
  var fab = h('button', { type: 'button', class: 'aichat-fab', title: 'Hỏi Trợ lý AI', 'aria-label': 'Hỏi Trợ lý AI', onclick: function () { setOpen(!S.open); } }, tiIcon('message-chatbot'));

  shellEl.appendChild(fab);
  shellEl.appendChild(panel);

  function hasWaiting() {
    return S.items.some(function (it) { return it.Status === 'PENDING' || it.Status === 'RUNNING'; });
  }

  function stopPoll() {
    if (S.timer && S.timer.stop) S.timer.stop();
    S.timer = null;
  }

  function syncPoll() {
    if (S.open && state.user && hasWaiting()) {
      if (!S.timer) S.timer = pollLoop(function () { return refresh(false); }, 2500);
    } else {
      stopPoll();
    }
  }

  function renderHeaderStatus() {
    quotaEl.textContent = S.limitToday > 0 ? (S.usedToday || 0) + '/' + S.limitToday : '';
    var msg = !S.installed ? 'Chưa cài đặt bảng dữ liệu hỏi đáp trên máy chủ.'
      : !S.enabled ? 'Trợ lý hỏi đáp đang tắt.'
      : !S.workerRunning ? 'Trợ lý đang ngoại tuyến – câu hỏi sẽ chờ xử lý.' : '';
    clear(warnEl);
    if (msg) {
      warnEl.appendChild(tiIcon('alert-triangle'));
      warnEl.appendChild(h('span', { text: msg }));
      warnEl.style.display = '';
    } else {
      warnEl.style.display = 'none';
    }
    var dis = !S.installed || !S.enabled;
    inputEl.disabled = dis;
    sendBtn.disabled = S.sending || dis;
  }

  function renderMsgs(scrollBottom) {
    var nearBot = scrollBottom || (msgsEl.scrollHeight - msgsEl.scrollTop - msgsEl.clientHeight < 48);
    clear(msgsEl);
    if (!S.items.length) {
      var quickQs = [
        ['Top máy dừng 24h', 'Top 5 máy dừng nhiều nhất 24 giờ qua và nguyên nhân chính?'],
        ['Khuôn trôi / quá hạn PM', 'Khuôn nào đang trôi thông số hoặc sắp quá hạn bảo dưỡng PM?'],
        ['Bệnh lặp tuần này', 'Tóm tắt các sự cố lặp lại đáng chú ý nhất trong tuần này?'],
        ['OEE & máy đang dừng', 'Tóm tắt OEE và các máy đang dừng hoặc báo lỗi hiện tại?']
      ];
      msgsEl.appendChild(h('div', { class: 'aichat-quick' }, quickQs.map(function (pair) {
        return h('button', {
          type: 'button',
          class: 'aichat-qbtn',
          text: pair[0],
          onclick: function () {
            if (S.sending || !S.installed || !S.enabled) return;
            inputEl.value = pair[1];
            sendQuestion();
          }
        });
      })));
    } else {
      S.items.forEach(function (it) {
        msgsEl.appendChild(h('div', { class: 'aichat-msg user' }, [
          h('div', { class: 'aichat-bubble', text: it.Question || '' }),
          it.CreatedAt ? h('div', { class: 'aichat-time', text: fmtDT(it.CreatedAt) }) : null
        ]));
        if (it.Status === 'PENDING' || it.Status === 'RUNNING') {
          msgsEl.appendChild(h('div', { class: 'aichat-msg bot' }, [
            h('div', { class: 'aichat-bubble wait' }, [h('span', { class: 'aichat-dot' }), h('span', { text: 'Đang trả lời…' })])
          ]));
        } else if (it.Status === 'ERROR') {
          msgsEl.appendChild(h('div', { class: 'aichat-msg bot' }, [
            h('div', { class: 'aichat-bubble err', text: it.ErrorText || 'Không trả lời được câu hỏi.' }),
            it.AnsweredAt ? h('div', { class: 'aichat-time', text: fmtDT(it.AnsweredAt) }) : null
          ]));
        } else {
          var ansBox = h('div', { class: 'aichat-bubble' });
          aiChatRenderAnswer(ansBox, it.Answer || '');
          msgsEl.appendChild(h('div', { class: 'aichat-msg bot' }, [
            ansBox,
            it.AnsweredAt ? h('div', { class: 'aichat-time', text: fmtDT(it.AnsweredAt) }) : null
          ]));
        }
      });
    }
    if (nearBot) setTimeout(function () { msgsEl.scrollTop = msgsEl.scrollHeight; }, 0);
  }

  function renderThreads() {
    clear(threadsEl);
    threadsEl.style.display = S.threadsOpen ? '' : 'none';
    if (!S.threadsOpen) return;
    if (!S.threads) {
      threadsEl.appendChild(h('div', { class: 'aichat-thrempty', text: 'Đang tải…' }));
      return;
    }
    if (!S.threads.length) {
      threadsEl.appendChild(h('div', { class: 'aichat-thrempty', text: 'Chưa có cuộc hỏi đáp nào.' }));
      return;
    }
    S.threads.forEach(function (t) {
      var id = String(t.ThreadId || '');
      threadsEl.appendChild(h('button', {
        type: 'button',
        class: 'aichat-thritem' + (id === S.tid ? ' on' : ''),
        onclick: function () {
          S.tid = id;
          saveTid(id);
          S.threadsOpen = false;
          renderThreads();
          refresh(true);
        }
      }, [
        h('span', { class: 'aichat-thrq', text: t.FirstQuestion || '(Cuộc hỏi đáp)' }),
        h('small', { class: 'aichat-thrmeta', text: (t.MessageCount || 0) + ' câu · ' + fmtDT(t.LastAt || t.CreatedAt) })
      ]));
    });
  }

  function refresh(scrollBottom) {
    if (!state.user || !S.open) return Promise.resolve();
    var mySeq = ++S.seq, tidAtCall = S.tid;
    var url = '/api/agent/chat' + (tidAtCall ? '?' + qs({ threadId: tidAtCall }) : '');
    return api('GET', url).then(function (d) {
      if (!state.user || !_aiChat || S.seq !== mySeq || S.tid !== tidAtCall) return;
      S.installed = d.installed !== false;
      S.enabled = d.enabled !== false;
      S.workerRunning = !!d.workerRunning;
      S.usedToday = d.usedToday;
      S.limitToday = d.limitToday;
      if (tidAtCall) S.items = d.items || [];
      renderHeaderStatus();
      renderMsgs(scrollBottom);
      syncPoll();
    }, function (e) {
      if (e && e.status === 400 && S.tid) {
        S.tid = ''; saveTid(''); S.items = [];
        renderMsgs(false);
        stopPoll();
      }
    });
  }

  function toggleThreads() {
    S.threadsOpen = !S.threadsOpen;
    if (!S.threadsOpen) { renderThreads(); return; }
    S.threads = null;
    renderThreads();
    api('GET', '/api/agent/chat/threads').then(function (d) {
      if (!_aiChat) return;
      S.threads = d.threads || [];
      renderThreads();
    }, function (e) {
      S.threads = [];
      renderThreads();
      fail(e);
    });
  }

  function newThread() {
    S.seq++;
    S.tid = '';
    saveTid('');
    S.items = [];
    S.threadsOpen = false;
    stopPoll();
    renderThreads();
    renderMsgs(true);
    inputEl.focus();
  }

  function sendQuestion() {
    if (S.sending || !S.installed || !S.enabled) return;
    var q = inputEl.value.trim();
    if (!q) return;
    S.sending = true;
    renderHeaderStatus();
    api('POST', '/api/agent/ask', { threadId: S.tid || '', question: q, pageCtx: aiChatPageCtx() }).then(function (r) {
      S.sending = false;
      if (!_aiChat) return;
      inputEl.value = '';
      if (r.threadId) { S.tid = String(r.threadId); saveTid(S.tid); }
      S.usedToday = r.usedToday;
      S.limitToday = r.limitToday;
      S.threadsOpen = false;
      renderThreads();
      if (!S.items.some(function (x) { return x.Id === r.id; })) {
        S.items.push({ Id: r.id, ThreadId: S.tid, Question: q, Status: 'PENDING', Answer: null, ErrorText: null, CreatedAt: localInput(new Date()) + ':00' });
      }
      renderHeaderStatus();
      renderMsgs(true);
      syncPoll();
      refresh(false);
    }, function (e) {
      S.sending = false;
      if (_aiChat) renderHeaderStatus();
      fail(e);
    });
  }

  function setOpen(on) {
    S.open = !!on;
    panel.classList.toggle('open', S.open);
    fab.classList.toggle('on', S.open);
    if (S.open) {
      renderHeaderStatus();
      renderMsgs(true);
      refresh(true);
      setTimeout(function () { if (S.open) inputEl.focus(); }, 0);
    } else {
      S.threadsOpen = false;
      renderThreads();
      stopPoll();
    }
  }

  inputEl.addEventListener('keydown', function (e) {
    if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) {
      e.preventDefault();
      sendQuestion();
    }
  });

  function onKey(e) {
    if (e.key === 'Escape' && S.open && !document.querySelector('.overlay')) setOpen(false);
  }
  document.addEventListener('keydown', onKey);

  _aiChat = {
    stop: function () {
      stopPoll();
      document.removeEventListener('keydown', onKey);
      if (fab.parentNode) fab.parentNode.removeChild(fab);
      if (panel.parentNode) panel.parentNode.removeChild(panel);
    }
  };
}
