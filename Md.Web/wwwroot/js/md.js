// MD client helpers: theme label (the theme itself is AmSpec.Web.Shared theme.js, key md.theme, light default - standard #6)
// and row-click for QuickGrid lists.
(function () {
  function label() {
    var mode = window.amspec ? window.amspec.theme() : 'light';
    var lbl = document.getElementById('themeLbl');
    if (lbl) lbl.textContent = mode === 'light' ? 'Light' : mode === 'dark' ? 'Dark' : 'Auto';
  }
  window.md = {
    cycleTheme: function () { window.amspec.cycleTheme(); label(); },
    refreshTheme: label
  };

  // Grids with class qg-rowlink: a click anywhere on a row opens the row's link (a.rowlink),
  // except on links, buttons and inputs inside the row.
  document.addEventListener('click', function (e) {
    var tr = e.target.closest && e.target.closest('table.qg-rowlink tbody tr');
    if (!tr || e.target.closest('a,button,input,select,textarea,label')) return;
    var a = tr.querySelector('a.rowlink');
    if (a) a.click();
  });
})();
