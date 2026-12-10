using System;
using System.Collections.Generic;

namespace QuanLyKhoWeb.Models.Entities;

public partial class DonHang
{
    public int MaDonHang { get; set; }

    public string MaCodeDonHang { get; set; } = null!;

    public int? MaKhachHang { get; set; }

    public int? MaNhanVien { get; set; }

    public int? MaKhuyenMai { get; set; }

    public DateTime? NgayDatHang { get; set; }

    public string? TrangThai { get; set; }

    public string? TrangThaiThanhToan { get; set; }

    public string HinhThucNhanHang { get; set; } = null!;

    public decimal TongTienHang { get; set; }

    public decimal TienGiamGia { get; set; }

    public decimal PhiVanChuyen { get; set; }

    // Thuế VAT 8%: chỉ áp khi người tạo đơn chọn; số tiền do trigger SQL tính
    // trên tiền hàng sau giảm giá (không gồm phí vận chuyển) và làm tròn lên.
    public bool ApDungThueVat { get; set; }

    public decimal TienThueVat { get; set; }

    public decimal ThanhTien { get; set; }

    public string? GhiChu { get; set; }

    public DateTime? NgayHuy { get; set; }

    public string? LyDoHuy { get; set; }

    // Trả hàng: thời điểm + lý do (đơn chuyển trạng thái DA_TRA)
    public DateTime? NgayTra { get; set; }

    public string? LyDoTra { get; set; }

    public DateTime? NgayTao { get; set; }

    public DateTime? NgayCapNhat { get; set; }

    public string? TenKhachHangGiao { get; set; }

    public string? SdtKhachHangGiao { get; set; }

    public string? DiaChiGiaoHang { get; set; }

    public virtual ICollection<ChiTietDonHang> ChiTietDonHangs { get; set; } = new List<ChiTietDonHang>();

    public virtual KhachHang? MaKhachHangNavigation { get; set; }

    public virtual KhuyenMai? MaKhuyenMaiNavigation { get; set; }

    // Danh sách chương trình khuyến mãi đã áp (đơn mới có thể áp nhiều chương trình).
    public virtual ICollection<DonHangKhuyenMai> DonHangKhuyenMais { get; set; } = new List<DonHangKhuyenMai>();

    public virtual NguoiDung? MaNhanVienNavigation { get; set; }

    public virtual ICollection<PhanBoXuatKhoTheoKe> PhanBoXuatKhoTheoKes { get; set; } = new List<PhanBoXuatKhoTheoKe>();

    public virtual VanDon? VanDon { get; set; }
}
