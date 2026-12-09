// Web (HTML) build: the browser's own mouse cursor never shows over the page; the game draws its own (GameCursor) in menus
// and none in play. A .jspre runs as soon as the game's code is loaded, before any scene, so no C# call is needed.
// The stylesheet's !important beats the cursor style Unity and the page template put on the canvas; the canvas also gets
// an inline !important (the only thing that could beat the stylesheet), re-applied if anything resets it.
(function () {
  if (typeof document === "undefined" || window.__orbitHideCursor) return;
  window.__orbitHideCursor = true;
  function addStyle() {
    var css = document.createElement("style");
    css.textContent = "html, body, canvas, #unity-container, #unity-canvas, #unity-loading-bar, #unity-footer { cursor: none !important; }";
    (document.head || document.documentElement).appendChild(css);
  }
  function hideOn(el) { if (el && el.style && el.style.getPropertyPriority("cursor") !== "important") el.style.setProperty("cursor", "none", "important"); }
  addStyle();
  document.addEventListener("mousemove", function (e) {
    hideOn(e.target);
    var c = document.querySelector("#unity-canvas") || document.querySelector("canvas");
    hideOn(c);
  }, true);
})();
