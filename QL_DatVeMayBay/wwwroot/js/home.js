(function () {
    'use strict';

    const root = document.getElementById('homeApp');
    if (!root) return;

    const isRoundTrip = root.dataset.roundTrip === '1';
    const daLoc = root.dataset.filtered === '1';
    const maKM = root.dataset.maKm || '';
    let nl = Number(root.dataset.nl || 1);
    let te = Number(root.dataset.te || 0);
    let eb = Number(root.dataset.eb || 0);

    const initDate = new Date(root.dataset.ngayDi || new Date().toISOString().slice(0, 10));
    let calYear = initDate.getFullYear();
    let calMonth = initDate.getMonth() + 1;

    const selOut = { cb: '', cb2: '', tier: '', fare: 0, tax: 0, fareChild: 0, fareInfant: 0, taxChild: 0, text: '' };
    const selRet = { cb: '', cb2: '', tier: '', fare: 0, tax: 0, fareChild: 0, fareInfant: 0, taxChild: 0, text: '' };

    window.showMapTip = function (text) {
        const el = document.getElementById('mapHoverTooltip');
        if (el) el.textContent = text;
    };

    window.pickMapDest = function (code) {
        const den = document.getElementById('sbDenSelect');
        const di = document.getElementById('sbDiSelect');
        if (!den || !di) return;
        if (di.value === code) di.value = code === 'SGN' ? 'HAN' : 'SGN';
        den.value = code;
        window.syncAirportOptions();
        const hero = document.getElementById('skyDynamicHero');
        if (hero) {
            hero.style.backgroundImage = `linear-gradient(120deg, rgba(185,28,28,0.82) 0%, rgba(23,50,86,0.72) 100%), url('/images/destinations/${code}.jpg')`;
        }
        document.getElementById('searchForm')?.scrollIntoView({ behavior: 'smooth' });
    };

    window.stepPax = function (kind, delta) {
        if (kind === 'nl') nl = Math.max(1, Math.min(9, nl + delta));
        if (kind === 'te') te = Math.max(0, Math.min(8, te + delta));
        if (kind === 'eb') eb = Math.max(0, Math.min(nl, eb + delta));
        if (nl + te + eb > 9) {
            if (kind === 'te') te = 9 - nl - eb;
            if (kind === 'eb') eb = Math.min(nl, 9 - nl - te);
            if (kind === 'nl') {
                const rem = 9 - nl;
                te = Math.min(te, rem);
                eb = Math.min(eb, rem - te);
            }
        }
        if (eb > nl) eb = nl;
        document.getElementById('nlInput').value = nl;
        document.getElementById('teInput').value = te;
        document.getElementById('ebInput').value = eb;
        document.getElementById('nlDisp').textContent = nl;
        document.getElementById('teDisp').textContent = te;
        document.getElementById('ebDisp').textContent = eb;
        document.getElementById('paxSummaryLabel').textContent = `${nl} NL, ${te} TE, ${eb} EB`;
    };

    window.toggleRoundTrip = function (roundTrip) {
        document.getElementById('loaiHanhTrinhInput').value = roundTrip ? 'KHU_HOI' : 'MOT_CHIEU';
        const col = document.getElementById('ngayVeCol');
        if (col) col.classList.toggle('d-none', !roundTrip);
    };

    window.syncAirportOptions = function () {
        const diSel = document.getElementById('sbDiSelect');
        const denSel = document.getElementById('sbDenSelect');
        if (!diSel || !denSel) return;
        const valDi = diSel.value;
        const valDen = denSel.value;
        Array.from(denSel.options).forEach(opt => { opt.disabled = (opt.value !== '' && opt.value === valDi); });
        Array.from(diSel.options).forEach(opt => { opt.disabled = (opt.value !== '' && opt.value === valDen); });
    };

    window.swapAirports = function () {
        const a = document.getElementById('sbDiSelect');
        const b = document.getElementById('sbDenSelect');
        if (!a || !b) return;
        [a.value, b.value] = [b.value, a.value];
        window.syncAirportOptions();
        window.loadFareCalendar();
    };

    window.syncReturnMinDate = function () {
        const d = document.getElementById('ngayDiInput')?.value;
        const v = document.getElementById('ngayVeInput');
        if (v && d) {
            v.min = d;
            if (v.value < d) v.value = d;
        }
    };

    function updateSidebar() {
        const calcLeg = (t) => {
            if (!t.cb) return { fare: 0, tax: 0 };
            return {
                fare: t.fare * nl + t.fareChild * te + t.fareInfant * eb,
                tax: t.tax * nl + t.taxChild * te
            };
        };

        const o = calcLeg(selOut);
        const r = isRoundTrip ? calcLeg(selRet) : { fare: 0, tax: 0 };
        const boxOut = document.getElementById('boxOutSummary');
        if (selOut.cb && boxOut) {
            boxOut.innerHTML = `<div class="fw-bold text-success">✓ Chuyến đi đã chọn</div><div>${window.escapeHtml(selOut.text)}</div>`;
        }
        const boxRet = document.getElementById('boxRetSummary');
        if (isRoundTrip && selRet.cb && boxRet) {
            boxRet.innerHTML = `<div class="fw-bold text-primary">✓ Chuyến về đã chọn</div><div>${window.escapeHtml(selRet.text)}</div>`;
        }

        const totalFare = o.fare + r.fare;
        const totalTax = o.tax + r.tax;
        const sideFare = document.getElementById('sideFare');
        const sideTax = document.getElementById('sideTax');
        const sideTotal = document.getElementById('sideTotal');
        if (sideFare) sideFare.textContent = totalFare.toLocaleString('vi-VN') + ' VNĐ';
        if (sideTax) sideTax.textContent = totalTax.toLocaleString('vi-VN') + ' VNĐ';
        if (sideTotal) sideTotal.textContent = (totalFare + totalTax).toLocaleString('vi-VN') + ' VNĐ';

        const ready = !!selOut.cb && (!isRoundTrip || !!selRet.cb);
        const btnNext = document.getElementById('btnNextPassengers');
        const hintEl = document.getElementById('btnNextHint');
        if (btnNext) btnNext.disabled = !ready;
        if (hintEl) {
            if (ready) {
                hintEl.className = 'small text-success text-center fw-semibold mt-1';
                hintEl.innerHTML = '<i class="bi bi-check-circle-fill me-1"></i>Sẵn sàng! Bấm để sang Bước 2: Nhập hành khách.';
            } else if (!selOut.cb) {
                hintEl.className = 'sky-disabled-hint justify-content-center text-center fw-semibold';
                hintEl.innerHTML = '<i class="bi bi-info-circle-fill"></i><span>Hãy chọn hạng vé chiều đi để tiếp tục</span>';
            } else {
                hintEl.className = 'sky-disabled-hint justify-content-center text-center fw-semibold';
                hintEl.innerHTML = '<i class="bi bi-info-circle-fill"></i><span>Còn thiếu chuyến chiều về — hãy chọn hạng vé chiều về</span>';
            }
        }
    }

    window.pickFare = function (dir, cb, cb2, tier, fareAdult, taxOne, fareChild, fareInfant, taxChild, di, den, gio, el) {
        const target = dir === 'DI' ? selOut : selRet;
        target.cb = cb;
        target.cb2 = cb2;
        target.tier = tier;
        target.fare = fareAdult;
        target.tax = taxOne;
        target.fareChild = fareChild;
        target.fareInfant = fareInfant;
        target.taxChild = taxChild;
        target.text = `${di} → ${den} | ${cb}${cb2 ? '+' + cb2 : ''} (${gio}) • Hạng ${tier}`;

        document.querySelectorAll(`.fare-cell[data-dir="${dir}"]`).forEach(c => c.classList.remove('selected'));
        el.classList.add('selected');

        const perkEl = document.getElementById('perk_' + dir + '_' + cb);
        if (perkEl) {
            const perkMap = {
                FIR: '✓ Hạng Nhất (FIR): Hành lý ký gửi 40kg + Phòng chờ sang trọng + Suất ăn thượng hạng • Đổi chuyến trước ≥ 24h theo biểu phí cố định',
                BUS: '✓ Thương gia (BUS): Hành lý ký gửi 30kg + Phòng chờ Lotus + Ưu tiên Check-in & An ninh',
                ECO: '✓ Phổ thông (ECO): Hành lý xách tay 7–12kg • Hỗ trợ mua thêm ký gửi & chọn ghế ở Bước 3'
            };
            perkEl.textContent = perkMap[tier] || '';
            perkEl.classList.remove('d-none');
        }

        updateSidebar();
    };

    window.goToPassengers = async function () {
        const km = encodeURIComponent(maKM);
        let url = `/Booking/Passengers?maChuyenBayDi=${encodeURIComponent(selOut.cb)}&hangGheDi=${selOut.tier}&nguoiLon=${nl}&treEm=${te}&emBe=${eb}&maKM=${km}`;
        if (selOut.cb2) url += `&maChuyenBayDi2=${encodeURIComponent(selOut.cb2)}`;
        if (isRoundTrip && selRet.cb) {
            url += `&maChuyenBayVe=${encodeURIComponent(selRet.cb)}&hangGheVe=${selRet.tier}`;
            if (selRet.cb2) url += `&maChuyenBayVe2=${encodeURIComponent(selRet.cb2)}`;
        }
        if (document.body.dataset.skyAuth !== '1') {
            const fd = new FormData();
            fd.append('draftUrl', url);
            await window.skyFetch('/Account/SaveBookingDraft', { method: 'POST', body: fd, skySilent: true });
            window.location.href = `/Account/Login?returnUrl=${encodeURIComponent(url)}`;
            return;
        }
        window.location.href = url;
    };

    window.shiftCalendarMonth = function (delta) {
        calMonth += delta;
        if (calMonth < 1) { calMonth = 12; calYear--; }
        if (calMonth > 12) { calMonth = 1; calYear++; }
        window.loadFareCalendar();
    };

    let calAbort = null;
    window.loadFareCalendar = async function () {
        const di = document.getElementById('sbDiSelect')?.value;
        const den = document.getElementById('sbDenSelect')?.value;
        if (!di || !den || di === den) return;

        // Cập nhật nền Hero mượt mà theo sân bay đích
        const hero = document.getElementById('skyDynamicHero');
        if (hero) {
            hero.style.backgroundImage = `linear-gradient(125deg, rgba(15, 23, 42, 0.78) 0%, rgba(185, 28, 28, 0.72) 55%, rgba(23, 50, 86, 0.78) 100%), url('/images/destinations/${den}.jpg')`;
        }

        const grid = document.getElementById('fareCalGrid');
        const title = document.getElementById('calMonthTitle');
        if (title) title.textContent = `Đang tải lịch giá ${di} → ${den}...`;

        if (calAbort) { try { calAbort.abort(); } catch { } }
        calAbort = new AbortController();

        const selectedDi = document.getElementById('ngayDiInput')?.value || '';
        const dataForm = new FormData(document.getElementById('searchForm'));
        const query = new URLSearchParams({ di, den, thang: calMonth, nam: calYear, soNguoi: nl + te });
        ['hangGhe', 'maHang', 'cheDoBay', 'khungGio'].forEach(k => { if (dataForm.get(k)) query.set(k, dataForm.get(k)); });

        let data = null;
        try {
            const resp = await fetch('/Home/GiaTheoThang?' + query, { signal: calAbort.signal, cache: 'no-store' });
            if (!resp.ok) throw new Error('HTTP ' + resp.status);
            data = await resp.json();
        } catch (err) {
            if (err && err.name === 'AbortError') return;
            if (grid) grid.replaceChildren();
            if (title) title.textContent = 'Chưa tải được lịch giá. Vui lòng thử lại.';
            return;
        }

        if (title) title.textContent = `${data.tenThang} (${data.di} → ${data.den})`;
        if (!grid) return;
        grid.innerHTML = '';
        if (!data.days || data.days.length === 0) return;

        const firstDow = (new Date(data.days[0].ngay + 'T00:00:00').getDay() + 6) % 7;
        let html = '';
        for (let b = 0; b < firstDow; b++) html += '<div></div>';
        data.days.forEach(d => {
            const dis = !d.giaThapNhat || d.soChuyenBay <= 0;
            const cls = ['cal-day', 'sky-fade-item', dis ? 'disabled' : '', d.laNgayReNhat ? 'cheapest' : '', d.ngay === selectedDi ? 'selected' : ''].join(' ');
            const p = d.giaRutGon
                ? `<div class="fw-bold ${d.laNgayReNhat ? 'text-success' : 'text-danger'}">${window.escapeHtml(d.giaRutGon)}</div>`
                : '<div class="small text-muted">—</div>';
            html += `<div class="${cls}" ${dis ? '' : `onclick="pickCalendarDate('${d.ngay}')"`}><div class="small fw-semibold">${d.ngayTrongThang}</div>${p}</div>`;
        });
        grid.innerHTML = html;
    };

    window.selectNearbyDate = function (id, iso) {
        const el = document.getElementById(id);
        if (el) el.value = iso;
        window.syncReturnMinDate();
        document.getElementById('searchForm')?.requestSubmit();
    };

    window.pickCalendarDate = function (iso) {
        const el = document.getElementById('ngayDiInput');
        if (el) el.value = iso;
        window.syncReturnMinDate();
        document.getElementById('searchForm')?.submit();
    };

    document.addEventListener('DOMContentLoaded', function () {
        window.syncAirportOptions();
        window.syncReturnMinDate();

        const form = document.getElementById('searchForm');
        form?.addEventListener('submit', function (e) {
            const di = document.getElementById('sbDiSelect')?.value;
            const den = document.getElementById('sbDenSelect')?.value;
            if (di && den && di === den) {
                e.preventDefault();
                window.skyShowToast('Chuyến bay không hợp lệ', 'Sân bay đi và sân bay đến không được trùng nhau.', 'warning');
                return;
            }
            const loai = document.getElementById('loaiHanhTrinhInput')?.value;
            const ngayDi = document.getElementById('ngayDiInput')?.value;
            const ngayVe = document.getElementById('ngayVeInput')?.value;
            if (loai === 'KHU_HOI' && ngayVe && ngayVe < ngayDi) {
                e.preventDefault();
                window.skyShowToast('Ngày về không hợp lệ', 'Ngày về không được nhỏ hơn ngày đi.', 'warning');
            }
        });

        if (daLoc) window.loadFareCalendar();
    });
})();
