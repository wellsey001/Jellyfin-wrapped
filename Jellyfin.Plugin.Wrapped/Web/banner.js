/* JellyWrap home banner (option A: Aurora strip).
 * Loaded into Jellyfin's web client by the JellyWrap plugin. Shows a full-width
 * banner on the Home tab when the signed-in user's Wrapped is ready. */
(function () {
  'use strict';
  if (window.__jellyWrapBanner) return;
  window.__jellyWrapBanner = true;

  var ID = 'jellywrap-banner';
  var info = null;          // banner data for the current user
  var infoUser = null;      // which user it was fetched for
  var loading = false;

  var CSS = [
    '#' + ID + '{position:relative;z-index:2;overflow:hidden;display:flex;align-items:center;gap:16px;min-height:68px;padding:10px 12px 10px 3.3%;margin:0 0 1em;box-sizing:border-box;',
    'background:linear-gradient(90deg,#7b3fa0,#3b4fb0 55%,#0a6f9e);color:#fff;font-family:inherit;animation:jwIn .6s cubic-bezier(.2,.9,.3,1.2) both}',
    '#' + ID + '::after{content:"";position:absolute;top:0;bottom:0;left:-30%;width:30%;pointer-events:none;background:linear-gradient(100deg,transparent,rgba(255,255,255,.28),transparent);animation:jwShine 3.2s ease-in-out infinite}',
    '#' + ID + ' .jw-icon{display:flex;color:#ffe08a;flex:none;animation:jwTwinkle 2.4s ease-in-out infinite}',
    '#' + ID + ' .jw-text{display:flex;flex-direction:column;gap:2px;min-width:0;flex:1}',
    '#' + ID + ' .jw-title{font-size:18px;font-weight:800;letter-spacing:-.01em;line-height:1.2}',
    '#' + ID + ' .jw-sub{font-size:13px;color:rgba(255,255,255,.88);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}',
    '#' + ID + ' .jw-go{position:relative;z-index:1;display:flex;align-items:center;gap:8px;flex:none;background:#fff;color:#4a2470;text-decoration:none;font-weight:800;font-size:14px;padding:0 20px;height:44px;border-radius:999px;transition:transform .15s}',
    '#' + ID + ' .jw-go:hover{transform:scale(1.05)}',
    '#' + ID + ' .jw-close{position:relative;z-index:1;background:none;border:0;color:rgba(255,255,255,.85);width:44px;height:44px;display:flex;align-items:center;justify-content:center;padding:0;cursor:pointer;flex:none}',
    '#' + ID + ' .jw-close:hover{color:#fff}',
    '#' + ID + '.jw-out{animation:jwOut .35s ease forwards}',
    '@keyframes jwShine{0%{left:-30%}60%,100%{left:110%}}',
    '@keyframes jwTwinkle{50%{transform:rotate(18deg) scale(1.15)}}',
    '@keyframes jwIn{from{opacity:0;transform:translateY(-12px)}}',
    '@keyframes jwOut{to{opacity:0;transform:translateY(-12px);margin-bottom:-68px}}',
    '@media (max-width:640px){#' + ID + '{gap:12px;padding:10px 4px 10px 16px}#' + ID + ' .jw-title{font-size:16px}#' + ID + ' .jw-sub{display:none}',
    '#' + ID + ' .jw-go{background:none;color:#fff;padding:0 6px;text-decoration:underline;text-underline-offset:3px;font-size:13px}#' + ID + ' .jw-go svg{display:none}}',
    '@media (prefers-reduced-motion:reduce){#' + ID + ',#' + ID + '::after,#' + ID + ' .jw-icon{animation:none}}'
  ].join('');

  var SPARK = '<svg aria-hidden="true" width="26" height="26" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linejoin="round"><path d="M12 3l2.2 5.8L20 11l-5.8 2.2L12 19l-2.2-5.8L4 11l5.8-2.2z"/><path d="M19 3v4M17 5h4"/></svg>';
  var ARROW = '<svg aria-hidden="true" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M5 12h14M13 6l6 6-6 6"/></svg>';
  var CLOSE = '<svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round"><path d="M6 6l12 12M18 6 6 18"/></svg>';

  function esc(s) {
    return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) {
      return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
    });
  }

  function client() { return window.ApiClient; }
  function userId() { var c = client(); return c && c.getCurrentUserId ? c.getCurrentUserId() : null; }
  function dismissKey() { return 'jellywrap-dismissed-' + userId() + '-' + (info && info.year); }
  function isDismissed() { try { return localStorage.getItem(dismissKey()) === '1'; } catch (e) { return false; } }

  function addStyles() {
    if (document.getElementById(ID + '-css')) return;
    var st = document.createElement('style');
    st.id = ID + '-css';
    st.textContent = CSS;
    document.head.appendChild(st);
  }

  function fetchInfo() {
    var c = client(), uid = userId();
    if (!c || !uid || loading) return;
    if (infoUser === uid) { place(); return; }
    loading = true;
    c.getJSON(c.getUrl('Wrapped/Banner')).then(function (data) {
      info = data; infoUser = uid; loading = false;
      if (!data.show && window.console) console.info('JellyWrap banner hidden: ' + (data.reason || 'not ready'));
      place();
    }, function () { loading = false; infoUser = uid; info = null; });
  }

  function homeTarget() {
    // The visible Home tab's sections container.
    var pages = document.querySelectorAll('.homePage, #indexPage');
    for (var i = 0; i < pages.length; i++) {
      var p = pages[i];
      if (p.classList.contains('hide') || p.offsetParent === null) continue;
      var tab = p.querySelector('#homeTab') || p.querySelector('.tabContent.is-active') || p;
      var sections = tab.querySelector('.homeSectionsContainer') || tab.querySelector('.sections');
      if (sections) return sections;
    }
    return null;
  }

  function build() {
    var el = document.createElement('div');
    el.id = ID;
    el.setAttribute('role', 'region');
    el.setAttribute('aria-label', 'JellyWrap');
    var bits = [];
    if (info.hours) bits.push(info.hours.toLocaleString() + ' hours');
    if (info.topShow) bits.push('top show ' + info.topShow);
    if (info.personality) bits.push('you’re a ' + info.personality);
    var sub = bits.length ? bits.join(', ') + '. See how your year stacked up.' : 'See how your year stacked up.';
    sub = sub.charAt(0).toUpperCase() + sub.slice(1);
    el.innerHTML =
      '<div class="jw-icon">' + SPARK + '</div>' +
      '<div class="jw-text"><div class="jw-title">Your ' + esc(info.year) + ' JellyWrap is ready!</div>' +
      '<div class="jw-sub">' + esc(sub) + '</div></div>' +
      '<a class="jw-go" href="' + esc(client().getUrl('Wrapped') + '?year=' + info.year) + '">Unwrap it ' + ARROW + '</a>' +
      '<button class="jw-close" type="button" aria-label="Dismiss">' + CLOSE + '</button>';
    el.querySelector('.jw-close').addEventListener('click', function () {
      try { localStorage.setItem(dismissKey(), '1'); } catch (e) {}
      el.classList.add('jw-out');
      setTimeout(function () { if (el.parentNode) el.parentNode.removeChild(el); }, 380);
    });
    return el;
  }

  function place() {
    var existing = document.getElementById(ID);
    if (!info || !info.show || isDismissed() || infoUser !== userId()) {
      if (existing) existing.parentNode.removeChild(existing);
      return;
    }
    var target = homeTarget();
    if (!target) return;
    // Go INSIDE the sections container, as its first child. Other home-page
    // plugins (e.g. Media Bar) push that container down below their own
    // content, so the banner moves with it instead of being hidden behind them.
    if (existing && existing.parentNode === target && target.firstElementChild === existing) return;
    if (existing) existing.parentNode.removeChild(existing);
    addStyles();
    target.insertBefore(build(), target.firstChild);
  }

  var pending = null;
  function check() {
    if (pending) return;
    pending = setTimeout(function () { pending = null; fetchInfo(); }, 250);
  }

  document.addEventListener('viewshow', check, true);
  window.addEventListener('hashchange', check);
  new MutationObserver(check).observe(document.documentElement, { childList: true, subtree: true });
  check();
})();
