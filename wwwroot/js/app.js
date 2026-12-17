/* =========================================================
   RABBENT — frontend core
   API client, JWT auth, shared UI helpers
   ========================================================= */
(function () {
    "use strict";

    const TOKEN_KEY = "rabbent_token";
    const USER_KEY = "rabbent_user";
    const PLACEHOLDER =
        "data:image/svg+xml;charset=UTF-8," +
        encodeURIComponent(
            '<svg xmlns="http://www.w3.org/2000/svg" width="600" height="800"><rect width="100%" height="100%" fill="#efe9df"/><text x="50%" y="50%" font-family="Georgia" font-size="26" fill="#b4aa9b" text-anchor="middle" dominant-baseline="middle">RABBENT</text></svg>'
        );

    /* ---------------- storage & auth ---------------- */
    function getToken() {
        return localStorage.getItem(TOKEN_KEY);
    }

    function getUser() {
        try {
            return JSON.parse(localStorage.getItem(USER_KEY) || "null");
        } catch (e) {
            return null;
        }
    }

    function saveAuth(data) {
        if (!data || !data.token) return;
        localStorage.setItem(TOKEN_KEY, data.token);
        if (data.user) localStorage.setItem(USER_KEY, JSON.stringify(data.user));
        renderAccountMenu();
        updateCartCount();
        updateWishlistCount();
    }

    function clearAuth() {
        localStorage.removeItem(TOKEN_KEY);
        localStorage.removeItem(USER_KEY);
    }

    function decodeToken(token) {
        try {
            var payload = token.split(".")[1];
            payload = payload.replace(/-/g, "+").replace(/_/g, "/");
            while (payload.length % 4) payload += "=";
            return JSON.parse(decodeURIComponent(escape(atob(payload))));
        } catch (e) {
            return null;
        }
    }

    function getRole() {
        var user = getUser();
        if (user && user.role) return user.role;
        var token = getToken();
        if (!token) return null;
        var data = decodeToken(token);
        if (!data) return null;
        return data["http://schemas.microsoft.com/ws/2008/06/identity/claims/role"] || data.role || null;
    }

    function isLoggedIn() {
        return !!getToken();
    }

    function isAdmin() {
        return getRole() === "Admin";
    }

    function currentPath() {
        return window.location.pathname + window.location.search;
    }

    function requireAuth() {
        if (!isLoggedIn()) {
            window.location.href = "/login?returnUrl=" + encodeURIComponent(currentPath());
            return false;
        }
        return true;
    }

    function requireAdmin() {
        if (!isLoggedIn()) {
            window.location.href = "/login?returnUrl=" + encodeURIComponent(currentPath());
            return false;
        }
        if (!isAdmin()) {
            toast("Administrator access is required.", "error");
            setTimeout(function () { window.location.href = "/"; }, 900);
            return false;
        }
        return true;
    }

    function logout() {
        clearAuth();
        window.location.href = "/login";
    }

    /* ---------------- api client ---------------- */
    async function api(path, options) {
        options = options || {};
        var headers = options.headers || {};
        var token = getToken();

        if (options.body && !(options.body instanceof FormData)) {
            headers["Content-Type"] = "application/json";
            if (typeof options.body !== "string") options.body = JSON.stringify(options.body);
        }
        if (token && options.auth !== false) {
            headers["Authorization"] = "Bearer " + token;
        }

        var response;
        try {
            response = await fetch(path, {
                method: options.method || "GET",
                headers: headers,
                body: options.body,
                cache: "no-store"
            });
        } catch (networkError) {
            throw { status: 0, message: "Network error. Please check your connection and try again." };
        }

        if (response.status === 204) return null;

        var contentType = response.headers.get("content-type") || "";
        var payload = null;
        if (contentType.indexOf("application/json") >= 0 || contentType.indexOf("problem+json") >= 0) {
            try { payload = await response.json(); } catch (e) { payload = null; }
        } else {
            try { payload = await response.text(); } catch (e) { payload = null; }
        }

        if (!response.ok) {
            var message = "Something went wrong. Please try again.";
            if (payload && typeof payload === "object") {
                if (payload.message) message = payload.message;
                else if (payload.errors) {
                    var keys = Object.keys(payload.errors);
                    if (keys.length) message = payload.errors[keys[0]][0];
                } else if (payload.title) message = payload.title;
            } else if (typeof payload === "string" && payload) {
                message = payload;
            }

            if (response.status === 401 && options.auth !== false) {
                clearAuth();
                var onAuthPage = /^\/(login|register)/.test(window.location.pathname);
                if (!onAuthPage) {
                    setTimeout(function () {
                        window.location.href = "/login?returnUrl=" + encodeURIComponent(currentPath());
                    }, 700);
                }
            }

            throw { status: response.status, message: message };
        }

        return payload;
    }

    /* ---------------- ui helpers ---------------- */
    function setLoading(show) {
        var el = document.getElementById("pageLoader");
        if (el) el.classList.toggle("show", !!show);
    }

    function toast(message, type) {
        var stack = document.getElementById("toastStack");
        if (!stack) return;
        var icons = { success: "bi-check-circle", error: "bi-exclamation-circle", info: "bi-info-circle" };
        var el = document.createElement("div");
        el.className = "toast-message " + (type || "");
        el.innerHTML = '<i class="bi ' + (icons[type] || icons.info) + '"></i><span>' + escapeHtml(message) + "</span>";
        stack.appendChild(el);
        setTimeout(function () {
            el.style.opacity = "0";
            el.style.transition = "opacity .3s";
            setTimeout(function () { el.remove(); }, 320);
        }, 3400);
    }

    function escapeHtml(value) {
        if (value === null || value === undefined) return "";
        return String(value)
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;")
            .replace(/'/g, "&#39;");
    }

    function money(value) {
        var n = Number(value || 0);
        return "Rs " + n.toLocaleString("en-PK", { minimumFractionDigits: 0, maximumFractionDigits: 2 });
    }

    function formatDate(value) {
        if (!value) return "";
        try {
            return new Date(value).toLocaleDateString("en-GB", { day: "2-digit", month: "short", year: "numeric" });
        } catch (e) {
            return "";
        }
    }

    function formatDateTime(value) {
        if (!value) return "";
        try {
            return new Date(value).toLocaleString("en-GB", {
                day: "2-digit", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit"
            });
        } catch (e) {
            return "";
        }
    }

    function stars(rating) {
        var r = Math.round(Number(rating || 0));
        var html = "";
        for (var i = 1; i <= 5; i++) {
            html += '<i class="bi ' + (i <= r ? "bi-star-fill" : "bi-star") + '"></i>';
        }
        return '<span class="stars">' + html + "</span>";
    }

    function statusPill(status) {
        return '<span class="status-pill" data-status="' + escapeHtml(status) + '">' + escapeHtml(status) + "</span>";
    }

    function paymentLabel(status) {
        return {
            AwaitingCollection: "Cash due on delivery",
            Collected: "Cash collected",
            AwaitingReceipt: "Receipt needed",
            AwaitingVerification: "Receipt under review",
            Verified: "Payment verified",
            Rejected: "Payment rejected",
            Cancelled: "Not charged"
        }[status] || status || "-";
    }

    function placeholderImage() {
        return PLACEHOLDER;
    }

    function productCard(p) {
        var hasDiscount = p.discountPrice !== null && p.discountPrice !== undefined && p.discountPrice < p.price;
        var img = p.imageUrl || PLACEHOLDER;
        var badges = "";
        if (!p.inStock) badges += '<span class="badge-soft badge-soft--light">Sold out</span>';
        if (hasDiscount) badges += '<span class="badge-soft badge-soft--sale">Sale</span>';

        return (
            '<article class="product-card">' +
                '<div class="product-card__media">' +
                    '<a href="/product/' + p.id + '" aria-label="' + escapeHtml(p.name) + '">' +
                        '<img src="' + escapeHtml(img) + '" alt="' + escapeHtml(p.name) + '" loading="lazy" onerror="this.src=\'' + PLACEHOLDER + '\'">' +
                    "</a>" +
                    (badges ? '<div class="product-card__badges">' + badges + "</div>" : "") +
                    '<div class="product-card__actions">' +
                        '<button type="button" class="icon-btn" title="Add to wishlist" onclick="Rab.addToWishlist(' + p.id + ')"><i class="bi bi-heart"></i></button>' +
                        '<a class="icon-btn" title="View product" href="/product/' + p.id + '"><i class="bi bi-arrow-right"></i></a>' +
                    "</div>" +
                "</div>" +
                '<div class="product-card__body">' +
                    (p.brand ? '<div class="product-card__brand">' + escapeHtml(p.brand) + "</div>" : "") +
                    '<h3 class="product-card__title"><a href="/product/' + p.id + '">' + escapeHtml(p.name) + "</a></h3>" +
                    '<div class="product-card__price">' +
                        "<span>" + money(p.effectivePrice) + "</span>" +
                        (hasDiscount ? "<del>" + money(p.price) + "</del>" : "") +
                    "</div>" +
                    (p.reviewCount > 0
                        ? '<div class="mt-1">' + stars(p.averageRating) + ' <span class="text-xs text-muted-soft">(' + p.reviewCount + ")</span></div>"
                        : "") +
                "</div>" +
            "</article>"
        );
    }

    function skeletonCards(count) {
        var html = "";
        for (var i = 0; i < count; i++) {
            html +=
                '<div class="skeleton-card">' +
                    '<div class="skeleton skeleton-img"></div>' +
                    '<div class="skeleton skeleton-line" style="width:60%"></div>' +
                    '<div class="skeleton skeleton-line" style="width:40%"></div>' +
                "</div>";
        }
        return html;
    }

    function renderPager(container, page, totalPages, onGo) {
        if (!container) return;
        if (!totalPages || totalPages <= 1) { container.innerHTML = ""; return; }
        var html = '<button type="button" data-page="' + (page - 1) + '" ' + (page <= 1 ? "disabled" : "") + '><i class="bi bi-chevron-left"></i></button>';
        var start = Math.max(1, page - 2);
        var end = Math.min(totalPages, page + 2);
        if (start > 1) html += '<button type="button" data-page="1">1</button>' + (start > 2 ? '<button type="button" disabled>…</button>' : "");
        for (var i = start; i <= end; i++) {
            html += '<button type="button" data-page="' + i + '" class="' + (i === page ? "active" : "") + '">' + i + "</button>";
        }
        if (end < totalPages) html += (end < totalPages - 1 ? '<button type="button" disabled>…</button>' : "") + '<button type="button" data-page="' + totalPages + '">' + totalPages + "</button>";
        html += '<button type="button" data-page="' + (page + 1) + '" ' + (page >= totalPages ? "disabled" : "") + '><i class="bi bi-chevron-right"></i></button>';
        container.innerHTML = html;
        container.querySelectorAll("button[data-page]").forEach(function (btn) {
            btn.addEventListener("click", function () {
                var target = parseInt(btn.getAttribute("data-page"), 10);
                if (!isNaN(target) && target >= 1 && target <= totalPages && target !== page) onGo(target);
            });
        });
    }

    /* ---------------- header widgets ---------------- */
    function renderAccountMenu() {
        var menu = document.getElementById("accountMenu");
        if (!menu) return;
        var user = getUser();
        if (!isLoggedIn() || !user) {
            menu.innerHTML =
                '<li><a class="dropdown-item" href="/login">Sign in</a></li>' +
                '<li><a class="dropdown-item" href="/register">Create account</a></li>';
            return;
        }
        menu.innerHTML =
            '<li><h6 class="dropdown-header">' + escapeHtml(user.fullName || "My account") + "</h6></li>" +
            '<li><a class="dropdown-item" href="/profile">My profile</a></li>' +
            '<li><a class="dropdown-item" href="/profile#orders">Order history</a></li>' +
            '<li><a class="dropdown-item" href="/wishlist">Wishlist</a></li>' +
            (isAdmin() ? '<li><a class="dropdown-item" href="/admin"><i class="bi bi-grid me-2"></i>Admin studio</a></li>' : "") +
            '<li><hr class="dropdown-divider"></li>' +
            '<li><a class="dropdown-item" href="#" onclick="Rab.logout();return false;">Sign out</a></li>';
    }

    async function updateCartCount() {
        var el = document.getElementById("cartCount");
        if (!el) return;
        if (!isLoggedIn()) { el.hidden = true; return; }
        try {
            var cart = await api("/api/cart");
            var count = cart && cart.totalItems ? cart.totalItems : 0;
            el.textContent = count;
            el.hidden = count <= 0;
        } catch (e) {
            el.hidden = true;
        }
    }

    async function updateWishlistCount() {
        var el = document.getElementById("wishlistCount");
        if (!el) return;
        if (!isLoggedIn()) { el.hidden = true; return; }
        try {
            var items = await api("/api/wishlist");
            var count = Array.isArray(items) ? items.length : 0;
            el.textContent = count;
            el.hidden = count <= 0;
        } catch (e) {
            el.hidden = true;
        }
    }

    async function loadNavCategories() {
        var menu = document.getElementById("navCategoryMenu");
        if (!menu) return;
        try {
            var categories = await api("/api/categories");
            if (!Array.isArray(categories) || !categories.length) return;
            menu.innerHTML = '<li><a class="dropdown-item" href="/shop">All collections</a></li>' +
                categories.map(function (c) {
                    return '<li><a class="dropdown-item" href="/shop?category=' + c.id + '">' + escapeHtml(c.name) + "</a></li>";
                }).join("");
        } catch (e) {
            /* silent */
        }
    }

    async function addToWishlist(productId) {
        if (!isLoggedIn()) {
            window.location.href = "/login?returnUrl=" + encodeURIComponent(currentPath());
            return;
        }
        try {
            await api("/api/wishlist", { method: "POST", body: { productId: productId } });
            toast("Added to your wishlist.", "success");
            updateWishlistCount();
        } catch (e) {
            toast(e.message || "Could not update wishlist.", "error");
        }
    }

    /* ---------------- admin shell ---------------- */
    function initAdminShell() {
        var toggleButtons = document.querySelectorAll("[data-admin-toggle]");
        var sidebar = document.getElementById("adminSidebar");
        var backdrop = document.querySelector(".admin-backdrop");
        toggleButtons.forEach(function (btn) {
            btn.addEventListener("click", function () {
                if (!sidebar) return;
                sidebar.classList.toggle("open");
                if (backdrop) backdrop.classList.toggle("show");
            });
        });

        document.querySelectorAll('[data-action="logout"]').forEach(function (link) {
            link.addEventListener("click", function (ev) {
                ev.preventDefault();
                logout();
            });
        });

        var user = getUser();
        var nameEl = document.querySelector(".admin-user__name");
        if (user && nameEl) nameEl.textContent = user.fullName || "Administrator";
    }

    /* ---------------- store settings & WhatsApp ---------------- */
    var settingsRequest = null;
    function storeSettings() {
        if (!settingsRequest) {
            settingsRequest = api("/api/store/settings", { auth: false }).catch(function () {
                settingsRequest = null;
                return { whatsApp: { isEnabled: false }, map: { isEnabled: false, addressLookupEnabled: false } };
            });
        }
        return settingsRequest;
    }

    // Official click-to-chat link. Returns null until the store has set its support number.
    function whatsAppUrl(settings, orderNumber) {
        if (!settings.isEnabled || !settings.number) return null;
        var message = orderNumber ? settings.orderMessage.split("{orderNumber}").join(orderNumber) : settings.supportMessage;
        return "https://wa.me/" + settings.number + "?text=" + encodeURIComponent(message);
    }

    async function showWhatsAppSupport() {
        var link = document.getElementById("whatsAppSupport");
        if (!link) return;
        var url = whatsAppUrl((await storeSettings()).whatsApp);
        if (!url) return;
        link.href = url;
        link.hidden = false;
    }

    function lineImage(item) {
        return '<img class="order-line__img" src="' + escapeHtml(item.imageUrl || PLACEHOLDER) + '" alt="" onerror="this.onerror=null;this.src=Rab.placeholderImage()">';
    }

    // Only paths on this site; anything else could send a signed-in customer to a copy of it.
    function safeReturnUrl(value) {
        if (!value) return null;
        try {
            var url = new URL(value, window.location.origin);
            var path = url.pathname + url.search + url.hash;
            return url.origin === window.location.origin && path.indexOf("//") !== 0 ? path : null;
        } catch (e) {
            return null;
        }
    }

    /* ---------------- boot ---------------- */
    function boot() {
        var page = document.body.getAttribute("data-page") || "";

        if (page === "admin") {
            if (!requireAdmin()) return;
            initAdminShell();
            return;
        }

        renderAccountMenu();
        loadNavCategories();
        showWhatsAppSupport();

        var authRequired = ["/cart", "/wishlist", "/checkout", "/profile"].some(function (prefix) {
            return window.location.pathname === prefix || window.location.pathname.indexOf(prefix + "/") === 0;
        });

        if (isLoggedIn()) {
            updateCartCount();
            updateWishlistCount();
        }

        if (authRequired && !requireAuth()) return;

        var path = window.location.pathname;
        if (path === "/login" || path === "/register") {
            if (isLoggedIn()) {
                var params = new URLSearchParams(window.location.search);
                window.location.href = safeReturnUrl(params.get("returnUrl")) || "/";
                return;
            }
        }
    }

    document.addEventListener("DOMContentLoaded", boot);

    /* ---------------- global API ---------------- */
    window.Rab = {
        api: api,
        toast: toast,
        setLoading: setLoading,
        money: money,
        escapeHtml: escapeHtml,
        formatDate: formatDate,
        formatDateTime: formatDateTime,
        stars: stars,
        statusPill: statusPill,
        paymentLabel: paymentLabel,
        productCard: productCard,
        skeletonCards: skeletonCards,
        renderPager: renderPager,
        placeholderImage: placeholderImage,
        getToken: getToken,
        getUser: getUser,
        saveAuth: saveAuth,
        clearAuth: clearAuth,
        isLoggedIn: isLoggedIn,
        isAdmin: isAdmin,
        getRole: getRole,
        logout: logout,
        requireAuth: requireAuth,
        requireAdmin: requireAdmin,
        updateCartCount: updateCartCount,
        updateWishlistCount: updateWishlistCount,
        addToWishlist: addToWishlist,
        safeReturnUrl: safeReturnUrl,
        storeSettings: storeSettings,
        whatsAppUrl: whatsAppUrl,
        lineImage: lineImage
    };
})();
