// Chọn MỘT ảnh theo đúng kiểu lưới ảnh sản phẩm (ô nét đứt dấu "+", ảnh xem trước,
// nút × để bỏ). Dùng cho ảnh thẻ nhân viên ở trang Thêm / Sửa / Thông tin cá nhân.
// Khác ảnh sản phẩm ở chỗ chỉ có 1 ảnh: chọn ảnh mới là thay ảnh cũ.
//
// Cách dùng trong view:
//   <div class="anh-luoi anh-luoi--logo" id="anhTheLuoi"
//        data-anh-mot="fileAnhThe" data-anh-cu="@Model.AnhTheHienTai"
//        data-nhan="Ảnh thẻ">
//       <button type="button" class="anh-o anh-o--them">…</button>
//   </div>
//   <input type="file" name="AnhThe" id="fileAnhThe" class="d-none" accept="image/*" />
//
// data-anh-cu : đường dẫn ảnh đang dùng trên server (rỗng khi chưa có).
(function () {
  document.querySelectorAll('[data-anh-mot]').forEach(function (luoi) {
    var inputFile = document.getElementById(luoi.getAttribute('data-anh-mot') || '');
    if (!inputFile) return;

    var nutThem = luoi.querySelector('.anh-o--them');
    var anhCu = (luoi.getAttribute('data-anh-cu') || '').trim();
    var anhMoi = null;   // File người dùng vừa chọn
    var urlMoi = null;   // Object URL để xem trước
    var nhan = luoi.getAttribute('data-nhan') || 'Ảnh';

    function taoNutXoa() {
      var b = document.createElement('button');
      b.type = 'button';
      b.className = 'anh-o__nut';
      b.setAttribute('data-act', 'xoa');
      b.setAttribute('aria-label', 'Bỏ ảnh');
      b.title = 'Bỏ ảnh';
      var i = document.createElement('i');
      i.className = 'bi bi-x-lg';
      b.appendChild(i);
      return b;
    }

    function veLai() {
      luoi.querySelectorAll('.anh-o:not(.anh-o--them)').forEach(function (o) { o.remove(); });
      var oThem = luoi.querySelector('.anh-o--them');
      var src = urlMoi || anhCu;

      if (src) {
        var o = document.createElement('div');
        o.className = 'anh-o';

        var img = document.createElement('img');
        img.src = src;
        img.alt = nhan;
        o.appendChild(img);

        var nhanO = document.createElement('span');
        nhanO.className = 'anh-o__so is-dai-dien';
        nhanO.textContent = nhan;
        o.appendChild(nhanO);

        // Chỉ hiện nút × khi vừa chọn ảnh mới (bỏ = quay lại ảnh đang dùng).
        if (urlMoi) {
          var thaoTac = document.createElement('div');
          thaoTac.className = 'anh-o__thao-tac';
          thaoTac.appendChild(taoNutXoa());
          o.appendChild(thaoTac);
        }

        luoi.insertBefore(o, oThem);
      }

      if (oThem) oThem.style.display = src ? 'none' : '';
    }

    function boChonFile() {
      if (urlMoi) { URL.revokeObjectURL(urlMoi); urlMoi = null; }
      anhMoi = null;
      inputFile.value = '';
    }

    if (nutThem) nutThem.addEventListener('click', function () { inputFile.click(); });

    inputFile.addEventListener('change', function () {
      var f = (inputFile.files || [])[0];
      if (!f) return;

      if (!f.type || f.type.indexOf('image/') !== 0) {
        alert('File "' + f.name + '" không phải là hình ảnh.');
        boChonFile();
        veLai();
        return;
      }
      if (f.size > 5 * 1024 * 1024) {
        alert('Ảnh "' + f.name + '" vượt quá 5MB, vui lòng chọn ảnh nhỏ hơn.');
        boChonFile();
        veLai();
        return;
      }

      if (urlMoi) URL.revokeObjectURL(urlMoi);
      anhMoi = f;
      urlMoi = URL.createObjectURL(f);
      veLai();
    });

    luoi.addEventListener('click', function (e) {
      var nutXoa = e.target.closest('.anh-o__nut');
      if (!nutXoa) return;
      if (nutXoa.getAttribute('data-act') !== 'xoa') return;
      // Chỉ bỏ ảnh VỪA CHỌN (chưa lưu) để quay lại ảnh đang dùng.
      boChonFile();
      veLai();
    });

    // Trước khi gửi: bảo đảm ô file chứa đúng file đã chọn
    var form = luoi.closest('form');
    if (form) {
      form.addEventListener('submit', function () {
        try {
          if (anhMoi) {
            var dt = new DataTransfer();
            dt.items.add(anhMoi);
            inputFile.files = dt.files;
          } else {
            inputFile.value = '';
          }
        } catch (e) { /* trình duyệt cũ: giữ nguyên input */ }
      });
    }

    veLai();
  });
})();
