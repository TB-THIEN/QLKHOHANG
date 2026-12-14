# QuanLyKhoWeb - Web quản lý kho (ASP.NET Core MVC)

Ứng dụng quản lý kho xây dựng bằng ASP.NET Core MVC (.NET 10), EF Core + Dapper, SQL Server,
xác thực bằng cookie, phân quyền theo vai trò và gửi OTP qua SMTP để đặt lại mật khẩu.

## Cấu trúc

```
.
├── database/
│   └── Do_An_Kho.sql          # File DUY NHẤT: tạo schema + dữ liệu mẫu + đủ 7 tính năng
├── QuanLyKhoWeb/
│   ├── QuanLyKhoWeb.slnx
│   └── QuanLyKhoWeb/          # Mã nguồn chính
│       ├── Controllers/
│       ├── Services/
│       ├── Models/
│       ├── Views/
│       ├── Middlewares/
│       └── wwwroot/
└── README.md
```

## Tính năng chính

- **Sản phẩm có giá vốn**: mỗi SKU lưu `gia_tien` (giá bán) và `gia_von`; giá vốn không được
  lớn hơn giá bán (chặn ở cả stored procedure và form nhập).
- **Đơn hàng áp nhiều chương trình khuyến mãi** cùng lúc (bảng `don_hang_khuyen_mai`), gồm
  ba loại: giảm theo %, giảm số tiền cố định và **mua X tặng Y** (hàng tặng ghi giá 0 nhưng
  vẫn trừ tồn kho). Chương trình được chọn từ listdown, bấm **Thêm** để áp nhiều mã.
- **Nhập giá sau thương lượng** khi tạo đơn: nhân viên gõ giá bán đã chốt với khách (trước
  khuyến mãi); mã giảm giá sẽ giảm trên chính giá này. Phần chênh lệch so với giá niêm yết
  cộng với tiền khuyến mãi được ghi vào `tien_giam_gia`.
- **Thuế VAT 8% tuỳ chọn khi tạo đơn**: tích ô *Áp dụng thuế VAT 8%* thì thuế tính trên
  tiền hàng sau giảm giá (không gồm phí ship), luôn làm tròn lên và được in ở chi tiết đơn,
  hóa đơn 58 mm, phiếu giao hàng và báo cáo; không tích thì đơn không cộng thuế và không in.
  Lợi nhuận trong báo cáo trừ phần VAT này ra.
- **Gộp vận chuyển vào chi tiết đơn**: gán nhân viên giao, đổi trạng thái giao và in phiếu
  giao ngay trang `DonHang/Details`; không còn menu Vận chuyển riêng.
- **Excel báo cáo đầy đủ**: sheet chi tiết đơn có khách, SĐT, địa chỉ, nhân viên, sản phẩm,
  số lượng, đơn giá, giá vốn, giảm giá, phí ship, thuế VAT, khách trả, trạng thái, khuyến mãi, lợi nhuận,
  ghi chú.
- **Hóa đơn 58 mm có tên công ty** (lấy từ `cau_hinh_cua_hang.ten_cua_hang`).
- **Tối đa 2 tài khoản Quản lý đang hoạt động**; tài khoản "Nghỉ làm" không tính vào giới hạn.
- **Giao diện đồng nhất theo ba nhóm màu**: (1) form thêm/sửa dùng xanh dương chủ đạo;
  (2) mọi cửa sổ thông báo (kể cả hộp xác nhận xóa) dùng chung một khung xanh dương,
  chỉ nút xóa/thùng rác giữ màu đỏ; (3) các dòng cảnh báo nghiệp vụ ngắn dùng một màu đỏ.
  Dải thông báo đầu trang: thành công xanh dương, lỗi đỏ.

## Cơ sở dữ liệu và nhật ký thao tác

- 27 bảng dữ liệu **không đặt khóa ngoại** (FK) theo yêu cầu. Quan hệ giữa các bảng vẫn
  được kiểm tra ở tầng nghiệp vụ/stored procedure trước khi ghi.
- **Mọi bảng đều có 5 cột audit**: `deleted`, `created_date`, `created_user`,
  `updated_date`, `updated_user`.
- `created_user` / `updated_user` lưu **tên đăng nhập web** đang thao tác. Ứng dụng gắn
  giá trị này vào `SESSION_CONTEXT(N'audit_user')` khi mở kết nối (cả EF Core và Dapper),
  nên ghi qua EF, Dapper hay stored procedure đều đúng người. Khi chạy SQL tay không có
  phiên đăng nhập, trigger dùng `SUSER_SNAME()` làm giá trị dự phòng.
- Mỗi bảng có trigger `trg_<tên_bảng>_audit` tự điền ngày/người tạo và cập nhật.
  `deleted` mặc định `0` và hiện là **cờ nhật ký**; hành vi xóa/hủy nghiệp vụ giữ nguyên.
- Mọi controller/action (kể cả endpoint JSON như trợ lý AI) đều yêu cầu cookie đăng nhập;
  mã người dùng luôn lấy từ claim `NameIdentifier`, không nhận `userId` do form/query gửi lên.

## Yêu cầu

- .NET SDK 10.0
- SQL Server (mặc định `localhost\SQLEXPRESS`, xác thực Windows)

## Cài đặt

1. Tạo cơ sở dữ liệu (chỉ cần **một** file, đã gộp mọi patch cũ):

   ```powershell
   sqlcmd -S .\SQLEXPRESS -E -i .\database\Do_An_Kho.sql
   ```

   Script sẽ xoá và tạo lại database `DO_AN_QLK`, gồm schema, dữ liệu mẫu và toàn bộ
   tính năng mới nhất (giá vốn, nhiều chương trình khuyến mãi, mua X tặng Y, giá sau
   thương lượng, tối đa 2 quản lý đang hoạt động). Không cần chạy thêm patch nào.
   Chạy trên database tên khác thì thay **tất cả** chỗ `DO_AN_QLK` trong file
   (các dòng `DB_ID` / `ALTER` / `DROP` / `CREATE` và mọi `USE DO_AN_QLK;`) bằng tên mới.

2. Cấu hình kết nối (nếu khác mặc định): sửa `ConnectionStrings:DefaultConnection`
   trong `appsettings.json`, hoặc dùng user-secrets:

   ```powershell
   cd QuanLyKhoWeb\QuanLyKhoWeb
   dotnet user-secrets init
   dotnet user-secrets set "ConnectionStrings:DefaultConnection" "..."
   ```

3. Cấu hình SMTP để dùng chức năng quên mật khẩu (tuỳ chọn). **Không ghi mật khẩu
   vào `appsettings.json`**:

   ```powershell
   dotnet user-secrets set "Smtp:User" "your@gmail.com"
   dotnet user-secrets set "Smtp:Pass" "<Gmail App Password 16 ký tự>"
   dotnet user-secrets set "Smtp:From" "your@gmail.com"
   ```

4. Cấu hình trợ lý AI (tuỳ chọn). Lấy khóa ở [Google AI Studio](https://aistudio.google.com/apikey),
   **không ghi vào `appsettings.json`**:

   ```powershell
   dotnet user-secrets set "Ai:ApiKey" "<khóa API>"
   ```

   Model mặc định là `gemini-3.5-flash-lite`; đổi bằng `Ai:Model` nếu tài khoản của bạn
   dùng model khác. Không có khóa thì khung chat vẫn hiện nhưng báo "chưa cấu hình".

5. Chạy:

   ```powershell
   dotnet run --project .\QuanLyKhoWeb\QuanLyKhoWeb
   ```

   Mở `https://localhost:7151` (hoặc `http://localhost:5213`).

   > Cấu hình đọc từ user-secrets chỉ có tác dụng khi `ASPNETCORE_ENVIRONMENT=Development`.
   > Nếu chạy bằng `dotnet run` không kèm profile, hãy đặt biến môi trường này trước.

## Trợ lý AI

Khung chat nổi ở góc phải dưới, **chỉ Quản lý** thấy. Trợ lý hiện hỗ trợ thêm nhân viên
và tra cứu nhân viên.

Cách hoạt động: model không ghi thẳng vào cơ sở dữ liệu. Khi đủ dữ liệu, nó gọi công cụ
`tao_nhan_vien`, công cụ này chỉ kiểm tra hợp lệ rồi tạo **bản nháp** trong bộ nhớ đệm
(hết hạn sau 10 phút, gắn với tài khoản đang đăng nhập). Quản lý phải bấm **Xác nhận**
thì mới thực sự gọi `sp_TaoNhanVien`.

- **Tên đăng nhập và mật khẩu đều do quản lý cung cấp** trong câu lệnh. Trợ lý không được
  tự sinh mật khẩu: thiếu mật khẩu thì nó hỏi lại, không tự đoán. Mật khẩu tối thiểu 6 ký tự.
- Mật khẩu quản lý đặt chỉ hiện **một lần** trong thẻ kết quả ngay sau khi tạo; nhân viên
  buộc đổi ở lần đăng nhập đầu (`phai_doi_mat_khau = 1`).
- Model chỉ được dùng 3 công cụ cố định: `liet_ke_vai_tro`, `tim_nhan_vien`, `tao_nhan_vien`.
- Trong lúc trợ lý đang xử lý, nút **Gửi** đổi thành nút **Tạm dừng**. Bấm vào đó thì
  trình duyệt ngắt request, máy chủ nhận tín hiệu huỷ và dừng luôn lượt gọi AI; bản nháp
  (nếu vừa kịp tạo nhưng chưa hiện ra) cũng bị xoá khỏi bộ nhớ đệm.
- Giới hạn 20 lượt / 5 phút / tài khoản (`Program.cs`, policy `"ai"`).
- Quy tắc kiểm tra dữ liệu nằm ở `Services/NhanVienService.cs`, dùng chung cho cả form
  Thêm nhân viên và trợ lý AI.

Mã liên quan: `Services/Ai/`, `Controllers/TroLyController.cs`, `Views/Shared/_TroLyAi.cshtml`,
`wwwroot/js/tro-ly-ai.js`, `wwwroot/css/tro-ly-ai.css`.

## Tài khoản mặc định

Script seed tạo tài khoản `admin` và `admin2` (đều vai trò Quản lý) với mật khẩu
mặc định `Admin@123` và cờ `phai_doi_mat_khau = 1` (bắt buộc đổi ở lần đăng nhập
đầu). **Hãy đổi mật khẩu ngay sau khi triển khai**, hoặc xoá phần seed tài khoản
trong script trước khi dùng thật.

## Bảo mật

- Không commit `appsettings` chứa bí mật, `.env`, chứng chỉ, dump CSDL (`*.bak`, `*.mdf`) —
  đã khai báo trong `.gitignore`.
- Không commit ảnh thẻ/CCCD nhân viên trong `wwwroot/images/staff/` (dữ liệu cá nhân).
- Mật khẩu và OTP được băm bằng BCrypt; toàn bộ POST dùng `ValidateAntiForgeryToken`.
- Giới hạn tần suất: đăng nhập 10 lần/phút/IP và khóa tài khoản 5 phút sau 5 lần sai;
  gửi OTP 5 lần/5 phút/IP, tối đa 5 mã/giờ/tài khoản; nhập sai OTP 5 lần thì mã bị hủy.
