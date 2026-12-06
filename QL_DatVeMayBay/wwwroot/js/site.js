/* ==========================================================================
   SkyVN Air V4 — Shared Frontend Core (site.js)
   Chức năng: escapeHtml, skyFetch (401/403 JSON), Toast, Theme Sáng/Tối,
              Hiệu ứng chuyển trang Fade + Thanh tiến trình, Khóa gửi đúp,
              Chuông thông báo Realtime & Trợ giúp thuật ngữ.
   ========================================================================== */
(function () {
    'use strict';

    window.escapeHtml = function (s) {
        return String(s ?? '').replace(/[&<>"']/g, function (m) {
            return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[m];
        });
    };

    window.skyShowToast = function (title, body, level) {
        var container = document.getElementById('skyToastContainer');
        if (!container || !window.bootstrap) return;
        var bg = 'text-bg-dark';
        if (level === 'Khẩn' || level === 'danger' || level === 'error') bg = 'text-bg-danger';
        else if (level === 'Cảnh báo' || level === 'warning') bg = 'text-bg-warning';
        else if (level === 'success') bg = 'text-bg-success';
        else if (level === 'info') bg = 'text-bg-primary';

        var closeCls = bg === 'text-bg-warning' ? 'btn-close' : 'btn-close btn-close-white';
        var el = document.createElement('div');
        el.className = 'toast align-items-center ' + bg + ' border-0 shadow-lg rounded-3';
        el.setAttribute('role', 'alert');
        el.innerHTML =
            '<div class="d-flex">' +
            '<div class="toast-body">' +
            '<div class="fw-bold mb-1">' + window.escapeHtml(title) + '</div>' +
            '<div class="small">' + window.escapeHtml(body) + '</div>' +
            '</div>' +
            '<button type="button" class="' + closeCls + ' me-2 m-auto" data-bs-dismiss="toast" aria-label="Đóng"></button>' +
            '</div>';
        container.appendChild(el);
        var toast = new bootstrap.Toast(el, { delay: 5500 });
        toast.show();
        el.addEventListener('hidden.bs.toast', function () { el.remove(); });
    };

    // Hộp thoại chuẩn khi phiên đăng nhập hết hạn (401) hoặc sai vai trò (403) trong AJAX
    window.skyShowAuthModal = function (opts) {
        if (!window.bootstrap) {
            if (opts && opts.primaryUrl) window.location.href = opts.primaryUrl;
            return;
        }
        var modalEl = document.getElementById('skyAuthNoticeModal');
        if (!modalEl) {
            modalEl = document.createElement('div');
            modalEl.id = 'skyAuthNoticeModal';
            modalEl.className = 'modal fade';
            modalEl.tabIndex = -1;
            modalEl.innerHTML =
                '<div class="modal-dialog modal-dialog-centered">' +
                '  <div class="modal-content rounded-4 border-0 shadow-lg">' +
                '    <div class="modal-header border-0 pb-0">' +
                '      <h5 class="modal-title fw-bold text-danger" id="skyAuthModalTitle"></h5>' +
                '      <button type="button" class="btn-close" data-bs-dismiss="modal" aria-label="Đóng"></button>' +
                '    </div>' +
                '    <div class="modal-body pt-2">' +
                '      <p class="small text-muted mb-0" id="skyAuthModalBody"></p>' +
                '    </div>' +
                '    <div class="modal-footer border-0 pt-1">' +
                '      <button type="button" class="btn btn-light btn-sm rounded-pill px-3" data-bs-dismiss="modal">Để sau</button>' +
                '      <a href="/Account/Login" id="skyAuthModalAction" class="btn btn-danger btn-sm rounded-pill px-4 fw-semibold">Đăng nhập lại</a>' +
                '    </div>' +
                '  </div>' +
                '</div>';
            document.body.appendChild(modalEl);
        }
        document.getElementById('skyAuthModalTitle').textContent = (opts && opts.title) || 'Cần đăng nhập lại';
        document.getElementById('skyAuthModalBody').textContent = (opts && opts.message) || 'Phiên đăng nhập của bạn đã hết hạn. Vui lòng đăng nhập lại để tiếp tục.';
        var act = document.getElementById('skyAuthModalAction');
        act.href = (opts && opts.primaryUrl) || ('/Account/Login?returnUrl=' + encodeURIComponent(window.location.pathname + window.location.search));
        act.textContent = (opts && opts.primaryLabel) || 'Đăng nhập ngay';
        bootstrap.Modal.getOrCreateInstance(modalEl).show();
    };

    // Hàm gọi API dùng chung — luôn gửi header AJAX và xử lý rõ 401/403/mạng
    window.skyFetch = async function (url, options) {
        var opts = Object.assign({}, options || {});
        var headers = new Headers(opts.headers || {});
        if (!headers.has('X-Requested-With')) headers.set('X-Requested-With', 'XMLHttpRequest');
        if (!headers.has('Accept')) headers.set('Accept', 'application/json');
        opts.headers = headers;

        var silent = Boolean(opts.skySilent);
        delete opts.skySilent;

        try {
            var res = await fetch(url, opts);
            var ct = (res.headers.get('content-type') || '').toLowerCase();
            var data = null;
            if (ct.indexOf('application/json') >= 0) {
                try { data = await res.json(); } catch (parseErr) {
                    console.warn('[skyFetch] Không đọc được JSON từ', url, parseErr);
                }
            }

            if (res.status === 401) {
                if (!silent) {
                    window.skyShowAuthModal({
                        title: 'Phiên đăng nhập đã hết',
                        message: (data && data.message) || 'Phiên đăng nhập của bạn đã hết hạn. Vui lòng đăng nhập lại để tiếp tục thao tác.',
                        primaryUrl: (data && data.loginUrl) || ('/Account/Login?returnUrl=' + encodeURIComponent(window.location.pathname + window.location.search)),
                        primaryLabel: 'Đăng nhập lại'
                    });
                }
                return { ok: false, status: 401, code: 'LOGIN_REQUIRED', data: data, response: res };
            }

            if (res.status === 403) {
                if (!silent) {
                    window.skyShowAuthModal({
                        title: 'Không đúng loại tài khoản',
                        message: (data && data.message) || 'Tài khoản hiện tại không có quyền thực hiện thao tác này.',
                        primaryUrl: (data && data.accessDeniedUrl) || '/Home/AccessDenied',
                        primaryLabel: 'Xem hướng dẫn quyền'
                    });
                }
                return { ok: false, status: 403, code: 'WRONG_ROLE', data: data, response: res };
            }

            return { ok: res.ok, status: res.status, data: data, response: res };
        } catch (netErr) {
            console.error('[skyFetch] Lỗi kết nối tới', url, netErr);
            if (!silent) {
                window.skyShowToast('Mất kết nối tạm thời', 'Không thể kết nối tới máy chủ SkyVN Air. Vui lòng kiểm tra mạng và thử lại.', 'Cảnh báo');
            }
            return { ok: false, status: 0, code: 'NETWORK_ERROR', error: netErr };
        }
    };

    // Thanh tiến trình tải trang mảnh trên cùng
    function showTopProgress() {
        var bar = document.getElementById('skyTopProgress');
        if (!bar) {
            bar = document.createElement('div');
            bar.id = 'skyTopProgress';
            bar.className = 'sky-top-progress no-print';
            document.body.appendChild(bar);
        }
        bar.classList.add('is-active');
    }
    function hideTopProgress() {
        var bar = document.getElementById('skyTopProgress');
        if (bar) bar.classList.remove('is-active');
    }
    window.skyProgressStart = showTopProgress;
    window.skyProgressDone = hideTopProgress;

    function initThemeToggle() {
        var savedTheme = localStorage.getItem('skyvn_theme') || 'light';
        document.documentElement.setAttribute('data-bs-theme', savedTheme);
        var icon = document.getElementById('themeIcon');
        if (icon) icon.className = savedTheme === 'dark' ? 'bi bi-sun-fill' : 'bi bi-moon-stars';

        var btn = document.getElementById('themeToggleBtn');
        if (btn && !btn.dataset.skyBound) {
            btn.dataset.skyBound = '1';
            btn.addEventListener('click', function () {
                var cur = document.documentElement.getAttribute('data-bs-theme') === 'dark' ? 'light' : 'dark';
                document.documentElement.setAttribute('data-bs-theme', cur);
                localStorage.setItem('skyvn_theme', cur);
                if (icon) icon.className = cur === 'dark' ? 'bi bi-sun-fill' : 'bi bi-moon-stars';
            });
        }
    }

    // Hiệu ứng chuyển trang Fade dự phòng cho trình duyệt chưa hỗ trợ MPA View Transitions
    function initPageFadeFallback() {
        var reduced = window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        var mainEl = document.querySelector('main');
        if (mainEl && !reduced) {
            mainEl.classList.add('sky-main-entering');
            requestAnimationFrame(function () {
                mainEl.classList.add('sky-main-entered');
            });
        }

        var supportsNativeMpa = typeof CSS !== 'undefined' && CSS.supports && CSS.supports('view-transition-name: test');
        document.addEventListener('click', function (e) {
            var a = e.target.closest('a[href]');
            if (!a) return;
            if (e.defaultPrevented || e.metaKey || e.ctrlKey || e.shiftKey || e.altKey || e.button !== 0) return;
            if (a.target && a.target !== '_self') return;
            if (a.hasAttribute('download') || a.dataset.noFade === '1') return;

            var href = a.getAttribute('href') || '';
            if (!href || href.startsWith('#') || href.startsWith('javascript:') || href.startsWith('mailto:') || href.startsWith('tel:')) return;
            if (/Pdf|ExportIcs|Download|\.pdf|\.ics/i.test(href)) return;

            var targetUrl;
            try { targetUrl = new URL(a.href, window.location.href); } catch { return; }
            if (targetUrl.origin !== window.location.origin) return;
            if (targetUrl.pathname === window.location.pathname && targetUrl.search === window.location.search && targetUrl.hash) return;

            showTopProgress();
            if (!supportsNativeMpa && !reduced && mainEl) {
                e.preventDefault();
                mainEl.classList.add('sky-main-leaving');
                setTimeout(function () { window.location.href = targetUrl.href; }, 170);
            }
        });

        window.addEventListener('pageshow', function () {
            hideTopProgress();
            if (mainEl) mainEl.classList.remove('sky-main-leaving');
        });
    }

    // Chống bấm đúp form & hiện trạng thái "Đang xử lý..."
    function initFormDoubleSubmitGuard() {
        document.addEventListener('submit', function (e) {
            var form = e.target;
            if (!form || form.tagName !== 'FORM') return;
            if (e.defaultPrevented) return;
            var method = (form.getAttribute('method') || 'get').toLowerCase();
            if (method !== 'post' && !form.hasAttribute('data-sky-lock-submit')) return;
            if (form.dataset.skySubmitting === '1') {
                e.preventDefault();
                return;
            }
            if (typeof form.checkValidity === 'function' && !form.checkValidity()) return;

            form.dataset.skySubmitting = '1';
            showTopProgress();

            var submitBtn = e.submitter || form.querySelector('button[type="submit"], input[type="submit"]');
            if (submitBtn && submitBtn.tagName === 'BUTTON' && !submitBtn.disabled) {
                var lockLabel = form.getAttribute('data-sky-lock-submit') || 'Đang xử lý...';
                submitBtn.dataset.origHtml = submitBtn.innerHTML;
                // Let the browser include the clicked button's name/value in the request.
                submitBtn.setAttribute('aria-disabled', 'true');
                submitBtn.innerHTML = '<span class="spinner-border spinner-border-sm me-1" role="status" aria-hidden="true"></span>' + window.escapeHtml(lockLabel);
                setTimeout(function () {
                    // Khôi phục nếu người dùng hủy điều hướng hoặc tải tệp
                    form.dataset.skySubmitting = '0';
                    submitBtn.removeAttribute('aria-disabled');
                    if (submitBtn.dataset.origHtml) submitBtn.innerHTML = submitBtn.dataset.origHtml;
                    hideTopProgress();
                }, 12000);
            }
        });
    }

    // Chuyển thông báo Flash sang Toast gọn nhẹ bổ sung (không gây bỏ sót khi cuộn)
    function initFlashToasts() {
        document.querySelectorAll('.sky-flash-alert').forEach(function (el) {
            var kind = el.dataset.flashKind || 'info';
            var title = el.dataset.flashTitle || 'Thông báo';
            var msg = el.dataset.flashMsg || '';
            if (msg) window.skyShowToast(title, msg, kind);
        });
    }

    // Chuông thông báo realtime dùng skyFetch (không catch rỗng)
    window.skyInitNotifications = function (isAuthenticated) {
        if (!isAuthenticated) return;

        async function refreshNotifications() {
            var result = await window.skyFetch('/ThongBao/Latest?top=10', { skySilent: true });
            var list = document.getElementById('notifDropdownList');
            var badge = document.getElementById('notifBadge');

            if (!result.ok || !result.data) {
                if (list) {
                    list.innerHTML = result.status === 401
                        ? '<div class="p-3 text-center"><div class="small text-muted mb-2">Phiên đăng nhập đã hết hạn.</div><a href="/Account/Login" class="btn btn-danger btn-sm rounded-pill px-3">Đăng nhập lại</a></div>'
                        : '<div class="p-3 text-center small text-muted">Không tải được thông báo. Vui lòng thử lại sau.</div>';
                }
                return;
            }

            var data = result.data;
            if (badge) {
                badge.textContent = data.unreadCount > 99 ? '99+' : data.unreadCount;
                badge.classList.toggle('d-none', data.unreadCount <= 0);
            }
            if (list) {
                if (!data.items || data.items.length === 0) {
                    list.innerHTML = '<div class="p-3 text-center text-muted small"><i class="bi bi-bell-slash d-block fs-4 mb-1 opacity-50"></i>Chưa có thông báo nào.</div>';
                } else {
                    list.innerHTML = data.items.map(function (n) {
                        var lvlCls = n.mucDo === 'Khẩn' ? 'bg-danger' : n.mucDo === 'Cảnh báo' ? 'bg-warning text-dark' : 'bg-secondary';
                        return '<a href="' + window.escapeHtml(n.duongDan || '/ThongBao') + '" class="list-group-item list-group-item-action ' + (n.daDoc ? '' : 'bg-body-secondary fw-semibold') + '" data-mark-read="' + n.maThongBao + '">' +
                            '<div class="d-flex justify-content-between align-items-center gap-1">' +
                            '<span class="text-truncate">' + window.escapeHtml(n.tieuDe) + '</span>' +
                            '<span class="badge ' + lvlCls + ' flex-shrink-0">' + window.escapeHtml(n.mucDo) + '</span>' +
                            '</div>' +
                            '<div class="text-muted text-truncate" style="font-size:0.78rem;">' + window.escapeHtml(n.noiDung) + '</div>' +
                            '<div class="text-muted" style="font-size:0.7rem;">' + window.escapeHtml(n.ngayTao) + '</div>' +
                            '</a>';
                    }).join('');
                    list.querySelectorAll('[data-mark-read]').forEach(function (a) {
                        a.addEventListener('click', function () {
                            window.skyFetch('/ThongBao/MarkReadAjax?id=' + encodeURIComponent(a.dataset.markRead), { method: 'POST', skySilent: true });
                        });
                    });
                }
            }
        }

        refreshNotifications();

        // Khi mở dropdown chuông thì làm mới ngay (nếu hết phiên sẽ hiện nút đăng nhập lại)
        var bellBtn = document.getElementById('notifBellBtn');
        if (bellBtn) {
            bellBtn.addEventListener('show.bs.dropdown', function () { refreshNotifications(); });
        }

        if (window.signalR) {
            var notifConn = new signalR.HubConnectionBuilder()
                .withUrl('/notificationHub')
                .withAutomaticReconnect()
                .build();
            notifConn.on('ReceiveNotification', function (n) {
                window.skyShowToast(n.tieuDe, n.noiDung, n.mucDo);
                refreshNotifications();
            });
            notifConn.start().catch(function (err) {
                console.warn('[NotificationHub] Tạm chưa kết nối được realtime:', err && err.message ? err.message : err);
            });
        }
    };

    document.addEventListener('DOMContentLoaded', function () {
        initThemeToggle();
        initPageFadeFallback();
        initFormDoubleSubmitGuard();
        initFlashToasts();

        // Chuyển modal ra trực tiếp body để tránh z-index stacking bug
        document.querySelectorAll('.modal').forEach(function (m) {
            if (m.parentElement !== document.body) document.body.appendChild(m);
        });

        // Reveal on scroll
        if ('IntersectionObserver' in window) {
            var observer = new IntersectionObserver(function (entries) {
                entries.forEach(function (entry, idx) {
                    if (entry.isIntersecting) {
                        setTimeout(function () { entry.target.classList.add('is-visible'); }, idx * 45);
                        observer.unobserve(entry.target);
                    }
                });
            }, { threshold: 0.08 });
            document.querySelectorAll('.reveal-on-scroll').forEach(function (el) { observer.observe(el); });
        }

        // Khởi tạo Popover trợ giúp thuật ngữ (?)
        if (window.bootstrap) {
            document.querySelectorAll('[data-bs-toggle="popover"]').forEach(function (el) {
                new bootstrap.Popover(el, { trigger: 'focus', html: false });
            });
            document.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(function (el) {
                new bootstrap.Tooltip(el);
            });
        }

        // Khởi động chuông nếu trang đánh dấu đã đăng nhập
        var isAuth = document.body.dataset.skyAuth === '1';
        window.skyInitNotifications(isAuth);
    });
})();


// PowerPoint-style Smooth Fade Transition cho mọi trang (Khách hàng & Admin/Nhân viên)
(function () {
    'use strict';
    window.addEventListener('pageshow', function () {
        document.body.classList.remove('sky-page-leaving');
    });

    document.addEventListener('click', function (e) {
        const link = e.target.closest('a[href]');
        if (!link) return;
        const href = link.getAttribute('href') || '';
        if (!href || href.startsWith('#') || href.startsWith('javascript:') || href.startsWith('mailto:') || href.startsWith('tel:')) return;
        if (link.target === '_blank' || link.hasAttribute('download') || link.dataset.bsToggle) return;
        if (e.ctrlKey || e.metaKey || e.shiftKey || e.altKey || e.button !== 0) return;
        if (/pdf=true|ExportETicketPdf|BoardingPassPdf|ReceiptPdf|\/Pdf\//i.test(href)) return;
        try {
            const targetUrl = new URL(href, window.location.href);
            if (targetUrl.origin !== window.location.origin) return;
            if (targetUrl.pathname === window.location.pathname && targetUrl.search === window.location.search) return;
            e.preventDefault();
            document.body.classList.add('sky-page-leaving');
            setTimeout(() => { window.location.href = targetUrl.href; }, 150);
        } catch { }
    });
})();
