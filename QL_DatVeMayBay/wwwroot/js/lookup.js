(function () {
    'use strict';

    window.openTicketPanel = function (selector) {
        const el = document.querySelector(selector);
        if (!el || !window.bootstrap) return;
        bootstrap.Collapse.getOrCreateInstance(el, { toggle: false }).show();
    };

    window.toggleCorpVat = function () {
        const v = document.getElementById('vatTypeSelect')?.value;
        const box = document.getElementById('corpVatFields');
        if (box) box.classList.toggle('d-none', v !== 'Doanh nghiệp');
    };

    window.updateExchangeEstimate = function (formEl, flightEl, seatEl) {
        if (!formEl || !flightEl || !seatEl) return;
        const oldFare = Number(formEl.dataset.oldFare || 0);
        const exchangeFee = Number(formEl.dataset.exchangeFee || 0);
        const paxType = formEl.dataset.paxType || 'Người lớn';
        const flightOpt = flightEl.options[flightEl.selectedIndex];
        const isIntl = flightOpt && flightOpt.dataset.intl === '1';
        const tax = Number(isIntl ? formEl.dataset.taxIntl : formEl.dataset.taxDom) || 0;
        const seatOpt = seatEl.options[seatEl.selectedIndex];
        const classFare = seatOpt ? Number(seatOpt.dataset.fare || 0) : 0;

        const baseForPax = paxType === 'Trẻ em' ? Math.round(classFare * 0.75) : classFare;
        const newTotal = baseForPax + tax;
        const diff = Math.max(0, newTotal - oldFare);
        const totalAdd = exchangeFee + diff;

        const feeOut = formEl.querySelector('[data-exchange-fee-out]');
        const diffOut = formEl.querySelector('[data-exchange-diff-out]');
        const totalOut = formEl.querySelector('[data-exchange-total-out]');
        if (feeOut) feeOut.textContent = exchangeFee.toLocaleString('vi-VN') + 'đ';
        if (diffOut) diffOut.textContent = (diff > 0 ? '+' : '') + diff.toLocaleString('vi-VN') + 'đ';
        if (totalOut) totalOut.textContent = totalAdd.toLocaleString('vi-VN') + 'đ';
    };

    window.loadAvailableSeatOptions = async function (maCB, selectId, ticketClass) {
        const sel = document.getElementById(selectId);
        if (!sel) return;
        sel.innerHTML = '<option value="">Đang tải danh sách ghế trống...</option>';
        const res = await window.skyFetch(`/Booking/GetAvailableSeats?maChuyenBay=${encodeURIComponent(maCB)}`);
        if (!res.ok || !Array.isArray(res.data)) {
            sel.innerHTML = '<option value="">Không tải được ghế trống</option>';
            return;
        }
        sel.innerHTML = '';
        const candidates = res.data.filter(seat => seat.maHangGhe === ticketClass ||
            (['BUS', 'FIR'].includes(ticketClass) && ['BUS', 'FIR'].includes(seat.maHangGhe)));
        if (!candidates.length) {
            sel.innerHTML = '<option value="">Chưa có ghế trống cùng khoang</option>';
            return;
        }
        candidates.forEach(s => {
            const opt = document.createElement('option');
            opt.value = s.maGhe;
            opt.textContent = `${s.soGhe} (${s.tenHangGhe})`;
            sel.appendChild(opt);
        });
    };

    window.loadSeatsForFlight = async function (flightSelId, seatSelId, hangInputId, formId) {
        const flightEl = document.getElementById(flightSelId);
        const sel = document.getElementById(seatSelId);
        const formEl = formId ? document.getElementById(formId) : null;
        if (!flightEl || !sel) return;
        const maCB = flightEl.value;
        sel.innerHTML = '<option value="">Đang tải ghế...</option>';
        const res = await window.skyFetch(`/Booking/GetAvailableSeats?maChuyenBay=${encodeURIComponent(maCB)}`);
        if (!res.ok || !Array.isArray(res.data)) {
            sel.innerHTML = '<option value="">Không tải được ghế trống</option>';
            return;
        }
        sel.innerHTML = '';
        res.data.forEach(s => {
            const opt = document.createElement('option');
            opt.value = s.maGhe;
            opt.dataset.hang = s.maHangGhe;
            opt.dataset.fare = s.giaThucTe;
            opt.textContent = `${s.soGhe} (${s.maHangGhe} - ${Number(s.giaThucTe).toLocaleString('vi-VN')}đ)`;
            sel.appendChild(opt);
        });
        if (res.data.length > 0 && hangInputId) {
            document.getElementById(hangInputId).value = res.data[0].maHangGhe;
        }
        window.updateExchangeEstimate(formEl, flightEl, sel);
        sel.onchange = function () {
            const opt = sel.options[sel.selectedIndex];
            if (opt && hangInputId) document.getElementById(hangInputId).value = opt.dataset.hang || 'ECO';
            window.updateExchangeEstimate(formEl, flightEl, sel);
        };
    };

    document.addEventListener('DOMContentLoaded', function () {
        const vatSelect = document.getElementById('vatTypeSelect');
        if (vatSelect) {
            vatSelect.addEventListener('change', window.toggleCorpVat);
            window.toggleCorpVat();
        }
    });
})();
