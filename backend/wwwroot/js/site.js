// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// ===== DARK / LIGHT MODE =====
document.addEventListener('DOMContentLoaded', function () {

    const toggleBtn = document.getElementById('theme-toggle');
    const icon = document.getElementById('theme-icon');

    // Tải lại theme đã lưu
    const savedTheme = localStorage.getItem('theme');
    if (savedTheme === 'dark') {
        document.documentElement.setAttribute('data-theme', 'dark');
        if (icon) icon.className = 'bi bi-moon-fill';
    } else {
        document.documentElement.setAttribute('data-theme', 'light');
        if (icon) icon.className = 'bi bi-sun-fill';
    }

    // Xử lý khi bấm nút toggle theme
    if (toggleBtn) {
        toggleBtn.addEventListener('click', function () {
            const currentTheme = document.documentElement.getAttribute('data-theme');

            if (currentTheme === 'dark') {
                document.documentElement.setAttribute('data-theme', 'light');
                localStorage.setItem('theme', 'light');
                if (icon) icon.className = 'bi bi-sun-fill';
            } else {
                document.documentElement.setAttribute('data-theme', 'dark');
                localStorage.setItem('theme', 'dark');
                if (icon) icon.className = 'bi bi-moon-fill';
            }
        });
    }
});

// ===== HAVERSINE DISTANCE FROM USER TO ROOM CARDS =====
window.initRoomDistanceBadges = function (prefixText) {
    const cards = document.querySelectorAll('[data-lat][data-lng]');
    if (!cards.length) return;

    const HUTECH_LAT = 10.8018;
    const HUTECH_LNG = 106.7144;
    // Nhan do _Layout dat trong data-cach-* de theo dung ngon ngu dang hien.
    const nhanViTri = prefixText || document.documentElement.dataset.cachBan || 'From you';
    const nhanTruong = document.documentElement.dataset.cachHutech || 'From HUTECH';
    const toRad = (deg) => (deg * Math.PI) / 180;
    const haversineKm = (lat1, lng1, lat2, lng2) => {
        const R = 6371;
        const dLat = toRad(lat2 - lat1);
        const dLng = toRad(lng2 - lng1);
        const a = Math.sin(dLat / 2) ** 2 +
            Math.cos(toRad(lat1)) * Math.cos(toRad(lat2)) * Math.sin(dLng / 2) ** 2;
        return 2 * R * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
    };

    const renderBadges = (uLat, uLng, label) => {
        cards.forEach((card) => {
            const lat = parseFloat(card.getAttribute('data-lat'));
            const lng = parseFloat(card.getAttribute('data-lng'));
            const badge = card.querySelector('.room-distance-badge');
            if (!badge || !Number.isFinite(lat) || !Number.isFinite(lng) || (lat === 0 && lng === 0)) return;
            const km = haversineKm(uLat, uLng, lat, lng);
            badge.textContent = `📍 ${label} ~${km.toFixed(1)} km`;
            badge.classList.remove('d-none');
        });
    };

    if (!navigator.geolocation) {
        renderBadges(HUTECH_LAT, HUTECH_LNG, nhanTruong);
        return;
    }

    navigator.geolocation.getCurrentPosition(
        (pos) => renderBadges(pos.coords.latitude, pos.coords.longitude, nhanViTri),
        () => renderBadges(HUTECH_LAT, HUTECH_LNG, nhanTruong),
        { enableHighAccuracy: false, timeout: 6000, maximumAge: 300000 }
    );
};