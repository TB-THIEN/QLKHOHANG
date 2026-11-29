// UX chung toàn web: sidebar mobile, alert tự ẩn, chống submit 2 lần, nút clear search.
(function () {
  // Nút menu: desktop thu gọn còn icon, mobile mở/đóng ngăn kéo
  var toggle = document.getElementById('sidebarToggle');
  var backdrop = document.getElementById('sidebarBackdrop');
  var mobile = window.matchMedia('(max-width: 980px)');

  function dongMenuMobile() { document.body.classList.remove('sidebar-open'); }

  function capNhatNutMenu() {
    if (!toggle) return;
    var mo = mobile.matches
      ? document.body.classList.contains('sidebar-open')
      : !document.body.classList.contains('sidebar-collapsed');
    toggle.setAttribute('aria-expanded', mo ? 'true' : 'false');
    toggle.setAttribute('aria-label', mo ? 'Thu gọn menu' : 'Mở menu');

    // Thu gọn: chỉ còn icon nên gắn tooltip tên mục menu
    var thuGon = !mobile.matches && document.body.classList.contains('sidebar-collapsed');
    document.querySelectorAll('.app-menu a').forEach(function (a) {
      var nhan = a.querySelector('.menu-text');
      if (thuGon && nhan) a.title = nhan.textContent.trim();
      else a.removeAttribute('title');
    });
  }

  if (toggle) {
    if (!mobile.matches && localStorage.getItem('khoMenuThuGon') === '1')
      document.body.classList.add('sidebar-collapsed');
    capNhatNutMenu();

    toggle.addEventListener('click', function () {
      if (mobile.matches) {
        document.body.classList.toggle('sidebar-open');
      } else {
        var thuGon = document.body.classList.toggle('sidebar-collapsed');
        localStorage.setItem('khoMenuThuGon', thuGon ? '1' : '0');
      }
      capNhatNutMenu();
    });
  }
  if (backdrop) backdrop.addEventListener('click', dongMenuMobile);
  document.addEventListener('keydown', function (e) {
    if (e.key === 'Escape') { dongMenuMobile(); capNhatNutMenu(); }
  });
  mobile.addEventListener('change', function () {
    dongMenuMobile();
    capNhatNutMenu();
  });

  // Ô tìm kiếm của từng trang: lọc danh sách và xổ gợi ý ngay khi gõ.
  // Mỗi ô tự khai báo data-url trỏ tới API gợi ý của trang đó.
  document.querySelectorAll('.otk').forEach(function (wrap) {
    var input = wrap.querySelector('.otk-input');
    var box = wrap.querySelector('.otk-results');
    var clear = wrap.querySelector('.otk-clear');
    var suggestUrl = wrap.dataset.url || '';
    var suggestions = suggestUrl.indexOf('?') >= 0 ? suggestUrl + '&q=' : suggestUrl + '?q=';
    var timer = null, controller = null, items = [], activeIdx = -1;

    function dongGoiY() {
      box.hidden = true; box.innerHTML = ''; items = []; activeIdx = -1;
      input.setAttribute('aria-expanded', 'false');
    }
    function moGoiY() {
      box.hidden = false;
      input.setAttribute('aria-expanded', 'true');
    }
    function veThongBao(text, icon) {
      box.innerHTML = '';
      var d = document.createElement('div');
      d.className = 'otk-empty';
      d.innerHTML = '<i class="bi ' + (icon || 'bi-search') + '"></i><span></span>';
      d.querySelector('span').textContent = text;
      box.appendChild(d);
      items = []; activeIdx = -1;
      moGoiY();
    }
    function veGoiY(list) {
      box.innerHTML = ''; items = []; activeIdx = -1;
      var nhomTruoc = null;
      list.forEach(function (item) {
        if (item.nhom !== nhomTruoc) {
          var h = document.createElement('div');
          h.className = 'otk-group';
          h.textContent = item.nhom || 'Kết quả';
          box.appendChild(h);
          nhomTruoc = item.nhom;
        }
        var b = document.createElement('button');
        b.type = 'button'; b.className = 'otk-item'; b.setAttribute('role', 'option');
        var icon = document.createElement('span');
        icon.className = 'otk-item-icon';
        var i = document.createElement('i');
        i.className = 'bi ' + (item.icon || 'bi-search');
        icon.appendChild(i);
        var txt = document.createElement('span');
        txt.className = 'otk-item-text';
        var t = document.createElement('span');
        t.className = 'otk-item-title'; t.textContent = item.tieuDe || '';
        txt.appendChild(t);
        if (item.moTa) {
          var s = document.createElement('span');
          s.className = 'otk-item-sub'; s.textContent = item.moTa;
          txt.appendChild(s);
        }
        b.appendChild(icon); b.appendChild(txt);
        b.addEventListener('mousedown', function (e) { e.preventDefault(); });
        b.addEventListener('click', function () { if (item.url) window.location.href = item.url; });
        box.appendChild(b); items.push(b);
      });
      moGoiY();
    }
    async function taiGoiY(term) {
      if (!suggestUrl || !term) { dongGoiY(); return; }
      if (controller) controller.abort();
      controller = typeof AbortController !== 'undefined' ? new AbortController() : null;
      box.innerHTML = '<div class="otk-loading"><span class="spinner-border spinner-border-sm" aria-hidden="true"></span><span>Đang tìm...</span></div>';
      items = []; activeIdx = -1; moGoiY();
      try {
        var res = await fetch(suggestions + encodeURIComponent(term), { signal: controller ? controller.signal : undefined });
        if (!res.ok) throw new Error('http');
        var list = await res.json();
        if (input.value.trim() !== term) return;
        if (!list.length) veThongBao('Không có gợi ý cho “' + term + '”. Nhấn Enter để lọc danh sách.', 'bi-search');
        else veGoiY(list);
      } catch (e) {
        if (e && e.name === 'AbortError') return;
        if (input.value.trim() === term) veThongBao('Không tải được gợi ý, nhấn Enter để lọc danh sách.', 'bi-exclamation-triangle');
      }
    }
    function toMauGoiY() {
      items.forEach(function (b, i) { b.classList.toggle('active', i === activeIdx); });
      if (activeIdx >= 0) items[activeIdx].scrollIntoView({ block: 'nearest' });
    }
    function syncClear() {
      if (clear) clear.hidden = !input.value.trim();
    }

    input.addEventListener('input', function () {
      syncClear();
      var term = input.value.trim();
      clearTimeout(timer);
      if (!term) {
        if (controller) controller.abort();
        dongGoiY();
        return;
      }
      timer = setTimeout(function () { taiGoiY(term); }, 220);
    });
    input.addEventListener('focus', function () {
      if (input.value.trim()) taiGoiY(input.value.trim());
    });
    input.addEventListener('keydown', function (e) {
      if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
        if (box.hidden && input.value.trim()) { e.preventDefault(); taiGoiY(input.value.trim()); return; }
        if (!items.length) return;
        e.preventDefault();
        activeIdx = e.key === 'ArrowDown'
          ? (activeIdx + 1) % items.length
          : (activeIdx - 1 + items.length) % items.length;
        toMauGoiY();
      } else if (e.key === 'Enter') {
        if (!box.hidden && items.length) {
          e.preventDefault();
          (activeIdx >= 0 ? items[activeIdx] : items[0]).click();
        } else {
          dongGoiY();
        }
      } else if (e.key === 'Escape') {
        dongGoiY();
      }
    });
    if (clear) clear.addEventListener('click', function () {
      input.value = ''; syncClear(); dongGoiY(); input.focus();
    });
    document.addEventListener('click', function (e) {
      if (!wrap.contains(e.target)) dongGoiY();
    });
    syncClear();
  });

  // Alert tự ẩn sau 6s (trừ lỗi validation)
  document.querySelectorAll('.alert-dismissible').forEach(function (el) {
    setTimeout(function () {
      try {
        var a = bootstrap.Alert.getOrCreateInstance(el);
        a.close();
      } catch (e) { el.style.display = 'none'; }
    }, 6000);
  });

  // Chống submit 2 lần + spinner cho nút chính
  document.querySelectorAll('form').forEach(function (f) {
    f.addEventListener('submit', function () {
      var btn = f.querySelector('button[type="submit"].btn-primary');
      if (btn && !btn.disabled) {
        btn.disabled = true;
        var old = btn.innerHTML;
        btn.dataset.oldHtml = old;
        btn.innerHTML = '<span class="spinner-border" aria-hidden="true"></span> Đang xử lý...';
        setTimeout(function () {
          btn.disabled = false;
          if (btn.dataset.oldHtml) btn.innerHTML = btn.dataset.oldHtml;
        }, 8000);
      }
    });
  });
})();

// Ô tiền (.money): gõ 150000 -> hiện 150.000; submit tự gỡ chấm để server nhận số nguyên.
// khiNap: giá trị server render từ cột decimal có thể là "1500000.00" (hoặc "1500000,00").
// Lúc nạp trang phải bỏ phần lẻ trước khi lọc chữ số, nếu không mỗi lần mở trang Sửa
// giá lại bị nhân 100. Khi người dùng đang gõ thì chỉ lọc chữ số (giữ nguyên số họ nhập).
// Chèn dấu chấm làm chuỗi dài ra nên phải đặt lại con trỏ theo đúng số chữ số phía trước
// con trỏ; nếu không con trỏ nhảy về cuối/đầu và người dùng gõ tiếp sẽ ra số sai.
function formatMoneyInput(el, khiNap) {
  var raw = String(el.value == null ? '' : el.value);
  var conTro = null;
  try { conTro = el.selectionStart; } catch (e) { conTro = null; }
  if (khiNap) {
    var thapPhan = raw.match(/^(\d+)[.,]\d{2}$/); // 1500000.00 / 1500000,00
    if (thapPhan) raw = thapPhan[1];
  }
  // Số chữ số nằm trước con trỏ (bỏ qua dấu chấm, khoảng trắng người dùng gõ)
  var soChuSoTruoc = null;
  if (conTro != null && conTro > 0) soChuSoTruoc = raw.slice(0, conTro).replace(/\D/g, '').length;
  var d = raw.replace(/\D/g, '').slice(0, 15);
  var hienThi = d.replace(/\B(?=(\d{3})+(?!\d))/g, '.');
  if (el.value !== hienThi) el.value = hienThi;
  // Đặt lại con trỏ ngay sau chữ số thứ N trong chuỗi đã định dạng
  if (soChuSoTruoc != null && el.ownerDocument.activeElement === el) {
    var viTri = 0, dem = 0;
    for (; viTri < hienThi.length; viTri++) {
      if (/\d/.test(hienThi.charAt(viTri))) {
        dem++;
        if (dem === soChuSoTruoc) { viTri++; break; }
      }
    }
    try { el.setSelectionRange(viTri, viTri); } catch (e) { /* trình duyệt cũ: bỏ qua */ }
  }
}
// Chạy ở pha capture để định dạng xong TRƯỚC các listener 'input' khác của trang
// (VD ô tóm tắt giá ở trang Tạo sản phẩm đọc lại .value ngay trong listener của nó).
document.addEventListener('input', function (e) {
  var t = e.target;
  if (t && t.classList && t.classList.contains('money')) formatMoneyInput(t);
}, true);
// Rời ô: chuẩn hóa lại một lần (đề phòng IME/autofill chèn ký tự lạ).
document.addEventListener('change', function (e) {
  var t = e.target;
  if (!t || !t.classList || !t.classList.contains('money')) return;
  // Bấm nút Lưu làm ô mất focus: listener 'submit' ở trên đã gỡ dấu chấm rồi,
  // nếu ở đây định dạng lại thì jQuery Validate thấy "1.500.000" và báo
  // "must be a number" dù người dùng nhập đúng. Chuỗi chỉ còn chữ số = vừa gỡ
  // dấu chấm để gửi lên server, giữ nguyên.
  if (/^\d+$/.test(t.value)) return;
  formatMoneyInput(t, true);
}, true);
document.addEventListener('submit', function (e) {
  var f = e.target;
  if (f && f.querySelectorAll) f.querySelectorAll('input.money').forEach(function (i) {
    i.value = i.value.replace(/\./g, '');
  });
}, true);
document.addEventListener('DOMContentLoaded', function () {
  document.querySelectorAll('input.money').forEach(function (el) {
    // Tắt autofill: trình duyệt có thể khôi phục giá trị cũ (sai) vào ô tiền khi tải lại.
    el.setAttribute('autocomplete', 'off');
    formatMoneyInput(el, true);
  });
});
// Submit bị chặn (validate thất bại) thì trang không chuyển đi: định dạng lại ô tiền
// cho dễ đọc, vì lúc gửi đã gỡ dấu chấm. setTimeout 0 để chạy SAU jQuery Validate.
// Phải đăng ký ở pha capture: nếu để bubble, jQuery Validate preventDefault +
// stopPropagation ngay tại form nên listener cấp document sẽ không được gọi.
document.addEventListener('submit', function (e) {
  var f = e.target;
  if (!f || !f.querySelectorAll) return;
  setTimeout(function () {
    // Chỉ định dạng lại khi form bị chặn (có ô báo lỗi); submit thành công thì
    // trang đã chuyển đi, không đụng vào giá trị nữa.
    if (!f.querySelector('.input-validation-error, .field-validation-error')) return;
    f.querySelectorAll('input.money').forEach(function (i) {
      if (/^\d+$/.test(i.value)) formatMoneyInput(i, true);
    });
  }, 0);
}, true);

// jQuery Validate kiểm tra ô ngay khi rời ô (blur/change) và thấy "5.550.000"
// (dấu chấm phân cách nghìn do formatMoneyInput chèn) nên báo "phải là số" dù
// người dùng nhập đúng. Normalizer chỉ áp cho ô .money: bỏ dấu chấm phân cách
// nghìn trước khi soát rule number/range, còn khi gửi form vẫn gửi chuỗi số
// nguyên như cũ. Đăng ký sau khi load jquery.validate (script này nằm trong
// _Layout, chạy sau jQuery) và trước khi unobtrusive parse form.
if (window.jQuery && jQuery.validator) {
  jQuery.validator.setDefaults({
    normalizer: function (value) {
      if (!value || !this.classList || !this.classList.contains('money')) return value;
      return String(value).replace(/\./g, '');
    }
  });
}

// Hộp gợi ý dùng chung (1 list duy nhất do web tự vẽ, đã bỏ datalist mặc định):
// hỗ trợ chuột, phím lên/xuống + Enter, Esc, và dòng tạo mới (tùy chọn).
// cfg: { url(term), icon, allowCreate, createText(term), excludeExact[], showOnFocus }
window.setupAutocomplete = function (txtId, boxId, cfg) {
  cfg = cfg || {};
  var txt = document.getElementById(txtId), box = document.getElementById(boxId);
  if (!txt || !box || typeof cfg.url !== 'function') return;
  var icon = cfg.icon || 'bi-tag';
  var allowCreate = cfg.allowCreate !== false;
  var showOnFocus = cfg.showOnFocus === true; // true = click/focus vào ô trống vẫn xổ list có sẵn
  var hidden = (cfg.excludeExact || []).map(function (x) { return x.trim().toLowerCase(); });
  var items = [], activeIdx = -1;

  function close() { box.style.display = 'none'; box.innerHTML = ''; items = []; activeIdx = -1; }
  // Chọn từ danh sách gợi ý chỉ gán value nên không phát sinh 'change'; báo cho
  // trang biết để đồng bộ các ô phụ thuộc (VD cờ "Được nhận vận đơn" theo vai trò).
  function baoDaChon(giaTri) {
    try { txt.dispatchEvent(new CustomEvent('chon-goi-y', { bubbles: true, detail: { giaTri: giaTri } })); }
    catch (e) { /* trình duyệt cũ: bỏ qua */ }
  }
  function paintActive() {
    items.forEach(function (b, i) { b.classList.toggle('active', i === activeIdx); });
  }
  // Vẽ list gợi ý từ term (dùng chung cho input + focus). isFocus = true khi xổ list lúc chưa gõ gì.
  async function render(term, isFocus) {
    term = (term || '').trim();
    // Ô trống + không bật showOnFocus -> đóng (giữ hành vi cũ cho các ô Sản phẩm)
    if (!term && !isFocus) { close(); return; }
    let list = [];
    try {
      const res = await fetch(cfg.url(term));
      list = await res.json();
    } catch (e) { close(); return; }
    // Nếu người dùng đã gõ tiếp trong lúc chờ fetch thì bỏ kết quả cũ
    if ((txt.value || '').trim() !== term && !isFocus) return;
    box.innerHTML = ''; items = []; activeIdx = -1;
    list.forEach(x => {
      const b = document.createElement('button');
      b.type = 'button'; b.className = 'role-suggest-item';
      b.innerHTML = '<i class="bi ' + icon + '"></i><span></span>';
      b.querySelector('span').textContent = x;
      // Chuột: mousedown chạy trước, đóng hộp và gỡ nút khỏi DOM nên phải báo ngay tại đây.
      // Bàn phím (Enter): chỉ có click nên vẫn phải báo ở click.
      b.addEventListener('mousedown', (ev) => { ev.preventDefault(); txt.value = x; close(); baoDaChon(x); });
      b.addEventListener('click', () => { txt.value = x; close(); txt.focus(); baoDaChon(x); });
      box.appendChild(b); items.push(b);
    });
    // Dòng tạo mới khi tên gõ chưa có sẵn (trừ các giá trị bị ẩn). Khi focus ô trống thì không hiện dòng này.
    var biAn = hidden.indexOf(term.toLowerCase()) >= 0;
    if (term && allowCreate && !biAn && !list.some(x => x.toLowerCase() === term.toLowerCase())) {
      const b = document.createElement('button');
      b.type = 'button'; b.className = 'role-suggest-item suggest-new';
      b.innerHTML = '<i class="bi bi-plus-circle"></i><span></span>';
      b.querySelector('span').textContent = typeof cfg.createText === 'function'
        ? cfg.createText(term) : 'Tạo mới "' + term + '"';
      b.addEventListener('mousedown', (ev) => { ev.preventDefault(); close(); });
      b.addEventListener('click', () => { close(); txt.focus(); });
      box.appendChild(b); items.push(b);
    }
    box.style.display = items.length ? 'block' : 'none';
  }
  txt.addEventListener('input', () => { render(txt.value, false); });
  // Click/focus vào ô: xổ toàn bộ danh sách có sẵn để chọn (yêu cầu combobox Vai trò)
  if (showOnFocus) {
    txt.addEventListener('focus', () => { render(txt.value, true); });
    txt.addEventListener('click', () => {
      if (box.style.display !== 'block') render(txt.value, true);
    });
  }
  txt.addEventListener('keydown', (e) => {
    if (box.style.display !== 'block' || !items.length) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      activeIdx = e.key === 'ArrowDown'
        ? (activeIdx + 1) % items.length
        : (activeIdx - 1 + items.length) % items.length;
      paintActive();
      items[activeIdx].scrollIntoView({ block: 'nearest' });
    } else if (e.key === 'Enter' && activeIdx >= 0) {
      e.preventDefault(); items[activeIdx].click();
    } else if (e.key === 'Escape') { close(); }
  });
  document.addEventListener('click', (e) => {
    if (!box.contains(e.target) && e.target !== txt) close();
  });
};

// Gợi ý vai trò (trang Thêm mới + Chi tiết nhân viên): combobox nhập + xổ list khi focus
// showOnFocus = true để click vào ô trống vẫn hiện tối đa 6 dòng + cuộn (đúng yêu cầu đồ án)
window.setupVaiTroAutocomplete = function (txtId, boxId, excludeExact) {
  window.setupAutocomplete(txtId, boxId, {
    url: term => '/NhanVien/GoiYVaiTro?term=' + encodeURIComponent(term),
    icon: 'bi-person-badge',
    allowCreate: true,
    showOnFocus: true,
    createText: term => 'Tạo vai trò mới "' + term + '"',
    excludeExact: excludeExact
  });
};

// Thông báo kiểm tra HTML5 mặc định của trình duyệt là tiếng Anh (theo ngôn ngữ
// trình duyệt), lẫn với giao diện tiếng Việt. Đổi sang câu tiếng Việt cho các lỗi
// phổ biến (bắt buộc, vượt max/min, sai định dạng...).
(function () {
  function thongBaoTiengViet(el) {
    var v = el.validity;
    if (!v || v.valid) return '';
    if (v.valueMissing) return el.tagName === 'SELECT'
      ? 'Vui lòng chọn một mục trong danh sách.'
      : 'Vui lòng nhập thông tin này.';
    if (v.rangeOverflow) return 'Giá trị phải nhỏ hơn hoặc bằng ' + el.max + '.';
    if (v.rangeUnderflow) return 'Giá trị phải lớn hơn hoặc bằng ' + el.min + '.';
    if (v.stepMismatch) return 'Giá trị không hợp lệ.';
    if (v.tooLong) return 'Nội dung quá dài.';
    if (v.tooShort) return 'Nội dung quá ngắn.';
    if (v.patternMismatch) return el.title || 'Giá trị không đúng định dạng.';
    if (v.typeMismatch) return 'Giá trị không đúng định dạng.';
    if (v.badInput) return 'Vui lòng nhập số hợp lệ.';
    return 'Giá trị không hợp lệ.';
  }
  document.addEventListener('invalid', function (e) {
    var el = e.target;
    if (!el || !el.setCustomValidity) return;
    var msg = thongBaoTiengViet(el);
    if (msg) el.setCustomValidity(msg);
  }, true);
  // Gõ/sửa lại thì xóa thông báo cũ để trình duyệt kiểm tra lại từ đầu.
  ['input', 'change'].forEach(function (ten) {
    document.addEventListener(ten, function (e) {
      var el = e.target;
      if (el && el.setCustomValidity && el.validationMessage) el.setCustomValidity('');
    }, true);
  });
})();
