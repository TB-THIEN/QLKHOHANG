/* ==========================================================================
   Thông báo kiểm tra dữ liệu của jQuery Validate bằng tiếng Việt.
   File này phải nạp NGAY SAU jquery.validate(.min).js (xem _ValidationScriptsPartial),
   vì site.js chạy trước khi thư viện kiểm tra tồn tại nên không đặt được ở đó.
   ========================================================================== */
(function ($) {
  if (!$ || !$.validator) return;

  $.extend($.validator.messages, {
    required: 'Vui lòng nhập thông tin này.',
    remote: 'Giá trị này đã được sử dụng, vui lòng chọn giá trị khác.',
    email: 'Vui lòng nhập địa chỉ email hợp lệ.',
    url: 'Vui lòng nhập địa chỉ trang web hợp lệ.',
    date: 'Vui lòng nhập ngày hợp lệ.',
    dateISO: 'Vui lòng nhập ngày theo dạng năm-tháng-ngày (YYYY-MM-DD).',
    number: 'Vui lòng nhập số.',
    digits: 'Vui lòng chỉ nhập chữ số.',
    creditcard: 'Vui lòng nhập số thẻ hợp lệ.',
    equalTo: 'Giá trị nhập lại không khớp.',
    extension: 'Vui lòng chọn tệp có định dạng hợp lệ.',
    maxlength: $.validator.format('Vui lòng nhập tối đa {0} ký tự.'),
    minlength: $.validator.format('Vui lòng nhập ít nhất {0} ký tự.'),
    rangelength: $.validator.format('Vui lòng nhập từ {0} đến {1} ký tự.'),
    range: $.validator.format('Vui lòng nhập giá trị từ {0} đến {1}.'),
    max: $.validator.format('Vui lòng nhập giá trị nhỏ hơn hoặc bằng {0}.'),
    min: $.validator.format('Vui lòng nhập giá trị lớn hơn hoặc bằng {0}.'),
    step: $.validator.format('Vui lòng nhập bội số của {0}.')
  });

  // Ô tiền (.money): bỏ dấu chấm phân cách nghìn trước khi soát rule number/range,
  // nếu không "5.550.000" sẽ bị báo "phải là số" dù người dùng nhập đúng.
  // Đặt ở đây để chắc chắn chạy trước khi unobtrusive đọc form.
  $.validator.setDefaults({
    normalizer: function (value) {
      if (!value || !this.classList || !this.classList.contains('money')) return value;
      return String(value).replace(/\./g, '');
    }
  });
})(window.jQuery);
