// If a dish or package photo cannot be loaded (deleted, not uploaded yet), show a light placeholder instead of a broken image.
(function () {
    var SVG = '<svg viewBox="0 0 24 24"><path d="M4 12h16a8 8 0 0 1-16 0z"/><path d="M9 7c-1-1 1-2 0-3M14 7c-1-1 1-2 0-3"/></svg>';
    function swap(img) {
        if (!img || img.dataset.phDone) return;
        var box = img.closest('.dish-img, .cl-img');
        if (!box) return;
        img.dataset.phDone = '1';
        img.style.display = 'none';
        if (!box.querySelector('.dish-ph')) {
            var ph = document.createElement('span');
            ph.className = 'dish-ph';
            ph.setAttribute('aria-hidden', 'true');
            ph.innerHTML = SVG;
            box.appendChild(ph);
        }
    }
    document.addEventListener('error', function (e) { if (e.target && e.target.tagName === 'IMG') swap(e.target); }, true);
    // photos that already failed before this script ran
    document.querySelectorAll('.dish-img img, .cl-img img').forEach(function (img) {
        if (img.complete && img.naturalWidth === 0) swap(img);
    });
})();
