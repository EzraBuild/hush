// Theme: follows the system until the visitor picks one; the choice is remembered on this device only.
(function () {
  var root = document.documentElement;
  var key = "hush-theme";
  var saved = null;
  try { saved = localStorage.getItem(key); } catch (e) { /* storage blocked: follow the system */ }
  var system = window.matchMedia && window.matchMedia("(prefers-color-scheme: light)").matches ? "light" : "dark";
  root.setAttribute("data-theme", saved || system);

  function label(button) {
    var next = root.getAttribute("data-theme") === "dark" ? "light" : "dark";
    button.setAttribute("aria-label", "Switch to " + next + " theme");
  }

  document.addEventListener("DOMContentLoaded", function () {
    var button = document.querySelector("[data-theme-toggle]");
    if (!button) { return; }
    label(button);
    button.addEventListener("click", function () {
      var next = root.getAttribute("data-theme") === "dark" ? "light" : "dark";
      root.setAttribute("data-theme", next);
      try { localStorage.setItem(key, next); } catch (e) { /* not remembered, still switched */ }
      label(button);
    });
  });
})();
