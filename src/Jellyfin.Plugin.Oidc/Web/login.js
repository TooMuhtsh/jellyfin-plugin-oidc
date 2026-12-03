// SPDX-License-Identifier: GPL-3.0-or-later
// Adds the OpenID Connect button to the Jellyfin login page. The native controls (user list,
// manual login, Quick Connect) are never hidden: password login always stays available.
// Login page detection follows DylanLatapie/jellyfin-plugin-sso-login (GPL-3.0).
(function () {
  'use strict';
  if (window.__jellyfinOidc) { return; }
  window.__jellyfinOidc = true;

  var MARK = 'data-jellyfin-oidc-button';
  var scriptUrl = (document.currentScript && document.currentScript.src) || '';
  // Served from .../oidc/assets/login.js: the API root is .../oidc/
  var api = scriptUrl ? new URL('../', scriptUrl).href : new URL('../oidc/', document.baseURI).href;
  var button = null;
  var pending = null;

  function loginPage() {
    var pages = document.querySelectorAll('#loginPage');
    for (var i = 0; i < pages.length; i++) {
      if (!pages[i].classList.contains('hide')) { return pages[i]; }
    }
    return null;
  }

  function loadCss() {
    if (document.querySelector('link[' + MARK + ']')) { return; }
    var link = document.createElement('link');
    link.rel = 'stylesheet';
    link.href = api + 'assets/login.css';
    link.setAttribute(MARK, '');
    document.head.appendChild(link);
  }

  function place(page) {
    if (!button || !button.Enabled || page.querySelector('[' + MARK + ']')) { return; }
    loadCss();
    var wrap = document.createElement('div');
    wrap.setAttribute(MARK, '');
    wrap.className = 'jellyfinOidc';
    var el = document.createElement('button');
    el.type = 'button';
    el.className = 'raised block emby-button jellyfinOidc-button';
    var label = document.createElement('span');
    label.textContent = button.Label;
    el.appendChild(label);
    el.addEventListener('click', function () { location.href = api + 'start'; });
    wrap.appendChild(el);
    var readOnly = page.querySelector('.readOnlyContent');
    var anchor = readOnly || page.firstElementChild || page;
    anchor.insertBefore(wrap, anchor.firstChild);
  }

  function refresh() {
    var page = loginPage();
    if (!page) { return; }
    if (button) { place(page); return; }
    if (pending) { return; }
    pending = fetch(api + 'button', { credentials: 'same-origin', cache: 'no-cache', headers: { Accept: 'application/json' } })
      .then(function (r) { return r.ok ? r.json() : null; })
      .then(function (data) {
        button = data;
        var current = loginPage();
        if (current) { place(current); }
      })
      .catch(function () { /* no button on error: password login is untouched */ })
      .then(function () { pending = null; });
  }

  // jellyfin-web dispatches "viewshow" without bubbling: listen in the capture phase.
  document.addEventListener('viewshow', function (e) {
    if (e.target && e.target.id === 'loginPage') { setTimeout(refresh, 0); }
  }, true);

  // Safety net if the event changes.
  var scheduled = false;
  new MutationObserver(function () {
    if (scheduled) { return; }
    scheduled = true;
    requestAnimationFrame(function () {
      scheduled = false;
      var page = loginPage();
      if (page && !page.querySelector('[' + MARK + ']')) { refresh(); }
    });
  }).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['class'] });

  refresh();
})();
