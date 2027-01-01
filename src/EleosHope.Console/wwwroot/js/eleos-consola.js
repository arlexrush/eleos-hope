// Minimal browser bridge for the Blazor console: read the session
// meta tags the server painted into the host page, ask the
// consented position for distance ordering, and report tab
// visibility so the silent poll pauses while hidden. No UI logic
// lives here; components and state are Blazor.
window.eleosConsola = {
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
      meta("eleos-pass-rejected")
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
  hidden: function () { return document.hidden; }
};
