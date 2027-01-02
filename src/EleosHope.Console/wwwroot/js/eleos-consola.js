// Minimal browser bridge for the Blazor console and page: read
// the session/page meta tags the server painted into the host
// page, ask the consented position for distance ordering, report
// tab visibility so the silent poll pauses while hidden, and the
// few page gestures Blazor cannot do alone (clipboard + open
// agent, scroll to a section, flow-video play/pause, reduced
// motion). No UI logic lives here; components and state are
// Blazor.
//
// Join-form draft (v4.15, Copilot PR #92): the confirmation
// host paints a real fallback form while WebAssembly
// downloads. Whatever the person types into it is captured
// here — this script loads before Blazor starts — so when
// Blazor replaces the form, JoinFormPage seeds its fields
// from the draft instead of starting empty. Only the
// fallback form is captured, never the Blazor one.
//
// Login draft (v4.18): same capture for the legacy-login
// fallback form, email and focused field only. The password
// is NEVER captured or held here: it stays in the real form
// field and posts directly, so a password typed into the
// fallback is retyped once Blazor starts.
(function () {
  var draft = { displayName: "", zone: "", organization: "", focusedId: "" };
  window.__eleosJoinDraft = draft;
  var loginDraft = { email: "", focusedId: "" };
  window.__eleosLoginDraft = loginDraft;
  function capture(el) {
    if (el && el.id in draft && el.form
        && el.form.id === "eleos-join-fallback-form") {
      draft[el.id] = el.value;
      return true;
    }
    return false;
  }
  function captureLogin(el) {
    if (!el || !el.form || el.form.id !== "eleos-login-fallback-form")
      return false;
    if (el.id === "email") loginDraft.email = el.value;
    // Focus is remembered for email and password alike; the
    // password value itself is never read.
    return el.id === "email" || el.id === "password";
  }
  // Anything typed or autofilled before this script ran.
  ["displayName", "zone", "organization"].forEach(function (id) {
    capture(document.getElementById(id));
  });
  captureLogin(document.getElementById("email"));
  // If the person is already typing when this script finishes
  // downloading, their focusin fired before the listener below
  // existed (v4.16, Copilot PR #93): capture the currently
  // focused fallback field too, or the draft keeps an empty
  // focusedId and JoinFormPage cannot restore the focus.
  var active = document.activeElement;
  if (capture(active)) draft.focusedId = active.id;
  if (captureLogin(active)) loginDraft.focusedId = active.id;
  document.addEventListener("input", function (e) {
    capture(e.target);
    captureLogin(e.target);
  });
  document.addEventListener("focusin", function (e) {
    if (capture(e.target)) draft.focusedId = e.target.id;
    if (captureLogin(e.target)) loginDraft.focusedId = e.target.id;
  });
})();
window.eleosConsola = {
  joinDraft: function () {
    var d = window.__eleosJoinDraft || {};
    return [d.displayName || "", d.zone || "",
            d.organization || "", d.focusedId || ""];
  },
  loginDraft: function () {
    var d = window.__eleosLoginDraft || {};
    return [d.email || "", d.focusedId || ""];
  },
  focusId: function (id) {
    var el = document.getElementById(id);
    if (el) el.focus();
  },
  sessionMeta: function () {
    function meta(name) {
      var el = document.querySelector('meta[name="' + name + '"]');
      return el ? el.content : "";
    }
    return [
      meta("eleos-signed-in"),
      meta("eleos-display-name"),
      meta("eleos-email"),
      meta("eleos-antiforgery"),
      meta("eleos-pass-rejected"),
      meta("eleos-page"),
      meta("eleos-role"),
      meta("eleos-resource"),
      meta("eleos-issuer"),
      meta("eleos-join-url"),
      meta("eleos-prompt"),
      meta("eleos-chatgpt-link"),
      meta("eleos-claude-link"),
      meta("eleos-return-url"),
      meta("eleos-client-id"),
      meta("eleos-scopes"),
      meta("eleos-suspended"),
      meta("eleos-authorize-fields")
    ];
  },
  position: function () {
    return new Promise(function (resolve) {
      if (!navigator.geolocation) { resolve(null); return; }
      navigator.geolocation.getCurrentPosition(
        function (pos) {
          resolve([pos.coords.latitude, pos.coords.longitude]);
        },
        function () { resolve(null); },
        { timeout: 10000 });
    });
  },
  hidden: function () { return document.hidden; },
  copyText: async function (text) {
    try { await navigator.clipboard.writeText(text); return true; }
    catch (e) { return false; }
  },
  joinAgent: async function (url, text) {
    var copied = false;
    try { await navigator.clipboard.writeText(text); copied = true; }
    catch (e) { copied = false; }
    window.open(url, '_blank');
    return copied;
  },
  scrollToId: function (id) {
    var el = document.getElementById(id);
    if (el) el.scrollIntoView({ behavior: 'smooth', block: 'start' });
  },
  selectPrompt: function () {
    var el = document.getElementById('promptText');
    if (el) { el.scrollIntoView({ block: 'center' }); el.select(); }
  },
  reducedMotion: function () {
    return !!(window.matchMedia
      && window.matchMedia('(prefers-reduced-motion: reduce)').matches);
  },
  videoPlay: function (id) {
    var video = document.getElementById(id);
    if (!video) return;
    var play = video.play();
    if (play) play.catch(function () { /* controls remain */ });
  },
  videoToggle: function (id) {
    var video = document.getElementById(id);
    if (!video) return false;
    if (video.paused) {
      var play = video.play();
      if (play) play.catch(function () { /* controls remain */ });
      return true;
    }
    video.pause();
    return false;
  }
};
