// Web build: hides the browser's own mouse cursor (the game draws its own), and:
// browsers leave fullscreen on Esc before the page sees the key, so Esc never reached the pause menu and the
// game shrank instead. While the page is fullscreen this locks Esc with the Keyboard Lock API (Chrome, Edge, Opera):
// a short Esc press goes to the game (pause menu), holding Esc for about two seconds still leaves fullscreen (the browser
// shows that hint). Browsers without the API (Firefox, Safari) keep their own Esc; the game then opens the pause menu
// when the window shrinks (GameUI). Called once at start-up by WebFullscreen.cs.
mergeInto(LibraryManager.library, {
  WebFullscreenEsc_Init: function () {
    if (typeof document === "undefined" || window.__orbitEscLock) return;
    window.__orbitEscLock = true;
    // The game draws its own cursor (GameCursor): hide the browser's over the page. Cursor.visible alone left it showing
    // (the page template and Unity reset the canvas's cursor style); !important wins over both.
    var css = document.createElement("style");
    css.textContent = "html, body, canvas, #unity-container, #unity-canvas { cursor: none !important; }";
    document.head.appendChild(css);
    function update() {
      var kb = navigator.keyboard;
      if (!kb || !kb.lock) return;
      var fs = document.fullscreenElement || document.webkitFullscreenElement;
      if (fs) kb.lock(["Escape"]).catch(function () {});
      else if (kb.unlock) kb.unlock();
    }
    document.addEventListener("fullscreenchange", update);
    document.addEventListener("webkitfullscreenchange", update);
    update();
  }
});
