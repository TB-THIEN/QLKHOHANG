using QuanLyKhoWeb.Models.Entities;

namespace QuanLyKhoWeb.Models.ViewModels;

public static class HienThiDonHang
{
    public const string DaHoanTien = "Đã trả hàng — Đã hoàn tiền";

    public static string? LyDoKhongTheTra(DonHang don) => don.TrangThai switch
    {
        "DA_TRA" => "Đơn này đã được trả hàng và ghi nhận hoàn tiền.",
        "CANCELLED" => "Đơn đã hủy.",
        not "COMPLETED" => "Chỉ đơn đã giao cho khách (Hoàn tất) mới trả hàng được.",
        _ when don.HinhThucNhanHang == "GIAO_HANG" && don.VanDon is { TrangThai: not "DA_GIAO" }
            => "Vận đơn chưa được xác nhận Đã giao.",
        _ => null
    };

    // Trạng thái hiển thị cạnh mã đơn:
    //  - Đơn giao hàng ưu tiên trạng thái vận đơn (Chưa giao / Đang giao / Đã giao).
    //  - Đơn nhận tại shop dùng trạng thái đơn hàng (Chờ xác nhận / Hoàn tất / Đã trả).
    // Trả về nhãn, lớp badge Bootstrap và mốc thời gian tương ứng để view in kèm.
    public static (string Nhan, string Lop, DateTime? Moc) TrangThaiHienThi(DonHang don)
    {
        if (don.TrangThai == "CANCELLED")
            return ("Đã hủy", "bg-secondary", don.NgayHuy);
        if (don.TrangThai == "DA_TRA")
            return ("Đã trả hàng", "bg-danger", don.NgayTra);
        if (don.TrangThai == "CHO_XAC_NHAN")
            return ("Chờ xác nhận", "bg-warning", don.NgayDatHang);

        if (don.HinhThucNhanHang == "GIAO_HANG" && don.VanDon != null)
        {
            return don.VanDon.TrangThai switch
            {
                "CHUA_GIAO" => ("Chưa giao", "bg-warning", don.VanDon.NgayCapNhat),
                "DANG_GIAO" => ("Đang giao", "bg-info", don.VanDon.NgayBatDauGiao ?? don.VanDon.NgayCapNhat),
                "DA_GIAO" => ("Đã giao", "bg-success", don.VanDon.NgayGiaoThanhCong ?? don.VanDon.NgayCapNhat),
                // Vận đơn cũ còn CHUA_HOAN_THANH: đơn đã xác nhận nhưng chưa bắt đầu giao.
                _ => ("Chưa giao", "bg-warning", don.VanDon.NgayCapNhat)
            };
        }

        if (don.TrangThai == "COMPLETED")
            return ("Hoàn tất", "bg-success", don.NgayCapNhat);
        return ("Đã xác nhận", "bg-info", don.NgayCapNhat);
    }
}
