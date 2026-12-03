// SPDX-License-Identifier: GPL-3.0-or-later
// Collects the Jellyfin session after a successful sign-in and hands it to jellyfin-web, or shows
// an error. Nothing from the server is written into this page: everything comes from the URL
// fragment and is displayed with textContent.
// The jellyfin-web storage keys ("jellyfin_credentials", "user-<id>-<serverId>", "enableAutoLogin")
// follow 9p4/jellyfin-plugin-sso, WebResponse.cs, and DylanLatapie/jellyfin-plugin-sso-login (GPL-3.0).
(function () {
  'use strict';

  var MESSAGES = {
    'disabled': "La connexion par le fournisseur d'identité est désactivée.",
    'invalid-state': 'Cette demande de connexion a expiré, a déjà servi ou a été commencée dans un autre navigateur. Recommencez depuis la page de connexion.',
    'denied': "La connexion a été annulée ou refusée par le fournisseur d'identité.",
    'unreachable': "Le fournisseur d'identité ne répond pas. Réessayez plus tard.",
    'not-in-group': "Votre compte n'a pas accès à ce serveur Jellyfin.",
    'no-account': "Aucun compte Jellyfin n'est associé à cette identité. Contactez l'administrateur.",
    'account-disabled': "Votre compte Jellyfin est désactivé.",
    'restricted': "La connexion n'est pas autorisée depuis cet endroit ou à cette heure.",
    'rate-limited': 'Trop de tentatives. Patientez une minute puis réessayez.',
    'handoff-failed': "La connexion a réussi mais n'a pas pu être finalisée dans ce navigateur. Réessayez.",
    'internal': 'Une erreur interne est survenue.'
  };
  var TIMEOUT_MS = 15000;

  // /<base>/oidc/complete -> /<base>
  var base = location.pathname.replace(/\/oidc\/complete\/?$/i, '');
  var webUrl = base + '/web/index.html';

  function $(selector) { return document.querySelector(selector); }

  function show(state) {
    document.querySelectorAll('[data-state]').forEach(function (el) {
      el.hidden = el.getAttribute('data-state') !== state;
    });
  }

  function showError(code, reference) {
    var known = Object.prototype.hasOwnProperty.call(MESSAGES, code) ? code : 'internal';
    $('[data-field="code"]').textContent = known;
    $('[data-field="message"]').textContent = MESSAGES[known];
    if (reference && /^[0-9a-f]{4,16}$/.test(reference)) {
      $('[data-field="ref"]').textContent = reference;
      $('[data-field="refWrap"]').hidden = false;
    }
    show('error');
  }

  function randomId() {
    var bytes = new Uint8Array(16);
    crypto.getRandomValues(bytes);
    return Array.prototype.map.call(bytes, function (b) { return ('0' + b.toString(16)).slice(-2); }).join('');
  }

  function deviceName() {
    var ua = navigator.userAgent;
    var browser = /Edg\//.test(ua) ? 'Edge' : /Firefox\//.test(ua) ? 'Firefox' : /Chrome\//.test(ua) ? 'Chrome' : /Safari\//.test(ua) ? 'Safari' : 'Web Browser';
    var os = /iPhone|iPad/.test(ua) ? ' iOS' : /Android/.test(ua) ? ' Android' : /Mac OS X/.test(ua) ? ' macOS' : /Windows/.test(ua) ? ' Windows' : /Linux/.test(ua) ? ' Linux' : '';
    return browser + os;
  }

  function readJson(key, fallback) {
    try { return JSON.parse(localStorage.getItem(key)) || fallback; } catch (e) { return fallback; }
  }

  // Stores the session the way jellyfin-web does, so it opens already signed in.
  function storeSession(result, serverInfo) {
    var serverId = result.ServerId;
    var user = result.User;
    var credentials = readJson('jellyfin_credentials', { Servers: [] });
    if (!Array.isArray(credentials.Servers)) { credentials.Servers = []; }

    var server = credentials.Servers.find(function (s) { return s && s.Id === serverId; });
    if (!server) {
      server = { Id: serverId, Name: serverInfo.ServerName, ManualAddress: location.origin + base, LastConnectionMode: 2 };
      credentials.Servers.push(server);
    }
    server.AccessToken = result.AccessToken;
    server.UserId = user.Id;
    server.DateLastAccessed = Date.now();

    localStorage.setItem('jellyfin_credentials', JSON.stringify(credentials));
    user.EnableAutoLogin = true;
    localStorage.setItem('user-' + user.Id + '-' + serverId, JSON.stringify(user));
    localStorage.setItem('enableAutoLogin', 'true');
  }

  function withTimeout(promise) {
    return Promise.race([
      promise,
      new Promise(function (_, reject) { setTimeout(function () { reject(new Error('timeout')); }, TIMEOUT_MS); })
    ]);
  }

  function complete(code) {
    var deviceId = localStorage.getItem('_deviceId2');
    if (!deviceId) {
      deviceId = randomId();
      localStorage.setItem('_deviceId2', deviceId);
    }

    var serverInfo = {};
    var flow = fetch(base + '/System/Info/Public', { credentials: 'same-origin' })
      .then(function (r) { return r.ok ? r.json() : {}; })
      .then(function (info) {
        serverInfo = info || {};
        return fetch(base + '/oidc/handoff', {
          method: 'POST',
          credentials: 'same-origin',
          headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
          body: JSON.stringify({
            Code: code,
            DeviceId: deviceId,
            DeviceName: deviceName(),
            AppName: 'Jellyfin Web',
            AppVersion: serverInfo.Version || '0'
          })
        });
      })
      .then(function (response) {
        return response.json().then(function (body) { return { ok: response.ok, body: body }; });
      });

    withTimeout(flow).then(function (res) {
      if (!res.ok || !res.body || !res.body.AccessToken) {
        showError(res.body && res.body.Code, res.body && res.body.Reference);
        return;
      }
      storeSession(res.body, serverInfo);
      show('success');
      location.replace(webUrl);
    }).catch(function () {
      showError('handoff-failed');
    });
  }

  $('[data-link="login"]').setAttribute('href', webUrl + '#/login');
  var params = new URLSearchParams(location.hash.replace(/^#/, ''));
  // The code is single-use: drop it from the address bar and history right away.
  history.replaceState(null, '', location.pathname);
  if (params.get('h')) {
    complete(params.get('h'));
  } else {
    showError(params.get('e') || 'internal', params.get('ref'));
  }
})();
