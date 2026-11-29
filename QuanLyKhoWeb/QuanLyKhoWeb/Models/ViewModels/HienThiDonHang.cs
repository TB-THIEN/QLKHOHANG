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
}
