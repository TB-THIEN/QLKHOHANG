using System.Globalization;
using QuanLyKhoWeb.Models.ViewModels;
using QuanLyKhoWeb.Services;

namespace QuanLyKhoWeb.Controllers
{
    /// <summary>
    /// Sinh file Excel .xlsx gộp cho trang Báo cáo:
    ///  - Sheet 1 "Tổng hợp 12 tháng": mỗi tháng gồm số đơn, tổng số hàng,
    ///    doanh thu, tỷ trọng, lũy kế và doanh thu bình quân/đơn.
    ///  - Xuất theo quý: sheet "Tổng hợp quý X" gồm 3 tháng của quý và 1 dòng
    ///    tổng hợp quý ở cuối.
    ///  - Sheet 2 "Chi tiết tháng X": danh sách đơn (và phiếu nhập) của tháng
    ///    người dùng đang chọn. Chỉ có khi trang Báo cáo đang lọc theo tháng.
    /// Không còn phần "Nhận xét nhanh" trong file.
    /// </summary>
    public static class BaoCaoExcelBuilder
    {
        private static readonly CultureInfo Vi = ExcelReportBuilder.Vi;

        public static string TenFile(BaoCaoVm vm)
        {
            var ten = vm.Quy is int q
                ? $"BaoCaoTongHop_Quy{q}_{vm.Nam}"
                : vm.Thang is int t
                    ? $"BaoCaoTongHop_Thang{t}_{vm.Nam}"
                    : $"BaoCaoTongHop_Nam{vm.Nam}";
            return ten + ".xlsx";
        }

        public static byte[] XayDung(BaoCaoVm vm)
        {
            var dsSheet = new List<OSheet>();
            if (vm.Quy is int quy)
                dsSheet.Add(DungTongHopQuy(vm, quy));
            else
                dsSheet.Add(DungTongHop(vm));

            if (vm.Thang is int thang)
            {
                if (vm.CheDo == "trahang")
                    dsSheet.Add(DungChiTietTraThang(vm, thang));
                else
                {
                    dsSheet.Add(DungChiTietThang(vm, thang));
                    if (vm.DonHangChiTiet.Count > 0)
                        dsSheet.Add(DungChiTietDonDayDu(vm, thang));
                }
            }

            return ExcelWriter.Ghi(dsSheet);
        }

        // =====================================================================
        //  SHEET 1 — TỔNG HỢP 12 THÁNG
        // =====================================================================
        private static OSheet DungTongHop(BaoCaoVm vm)
        {
            var b = new ExcelReportBuilder(new double[] { 15, 12, 17, 15, 13, 17, 14, 10, 10, 16 }, "VNĐ")
            {
                TenSheet = $"Tổng hợp 12 tháng {vm.Nam}"
            };

            var tongDon = vm.DoanhThuThang.Sum(x => x.SoDon);
            var tongHang = vm.DoanhThuThang.Sum(x => x.TongSoHang);
            var tongDonTra = vm.TraHangThang.Sum(x => x.SoDonTra);
            var tongHangTra = vm.TraHangThang.Sum(x => x.SoLuongTra);
            var tbDon = tongDon > 0 ? vm.DoanhThuCaNam / tongDon : 0m;

            b.TieuDeHanhChinh(
                $"BÁO CÁO TỔNG HỢP KINH DOANH NĂM {vm.Nam}",
                ("Kỳ báo cáo", $"12 tháng năm {vm.Nam}"),
                ("Tổng doanh thu", vm.DoanhThuCaNam.ToString("N0", Vi) + " đ"),
                ("Tổng số đơn", tongDon.ToString("N0", Vi) + " đơn"),
                ("Tổng số hàng", tongHang.ToString("N0", Vi) + " sản phẩm"),
                ("Doanh thu bình quân/đơn", tbDon.ToString("N0", Vi) + " đ"),
                ("Tổng đơn trả", tongDonTra.ToString("N0", Vi) + " đơn"),
                ("Tiền hoàn khách", vm.TienHoanCaNam.ToString("N0", Vi) + " đ"));

            b.AddRow(new() { [0] = ($"Bảng tổng hợp 12 tháng", OStyle.BoldLeft) });
            b.Merge($"A{b.DongHienTai}:{b.Col(b.SoCot - 1)}{b.DongHienTai}");
            b.Empty();
            b.Header(new[] { "Tháng", "Số đơn", "Tổng số hàng", "Doanh thu", "Tỷ trọng", "Lũy kế", "TB/đơn", "Đơn trả", "SL trả", "Tiền hoàn" });

            int dongDau = b.DongHienTai;
            decimal luyKe = 0;
            foreach (var t in vm.DoanhThuThang)
            {
                luyKe += t.DoanhThu;
                var tyTrong = vm.DoanhThuCaNam > 0 ? Math.Round(t.DoanhThu / vm.DoanhThuCaNam * 100, 1) : 0m;
                var tra = vm.TraHangThang.FirstOrDefault(x => x.Thang == t.Thang);
                b.AddRow(new()
                {
                    [0] = ($"Tháng {t.Thang}", OStyle.TextCenter),
                    [1] = (t.SoDon, OStyle.Integer),
                    [2] = (t.TongSoHang, OStyle.Integer),
                    [3] = ((double)t.DoanhThu, OStyle.Money),
                    [4] = ((double)(tyTrong / 100m), OStyle.Percent),
                    [5] = ((double)luyKe, OStyle.Money),
                    [6] = (t.SoDon > 0 ? (double)(t.DoanhThu / t.SoDon) : 0d, OStyle.Money),
                    [7] = (tra?.SoDonTra ?? 0, OStyle.Integer),
                    [8] = (tra?.SoLuongTra ?? 0, OStyle.Integer),
                    [9] = ((double)(tra?.TienHoan ?? 0m), OStyle.Money)
                });
            }
            int dongCuoi = b.DongHienTai - 1;

            b.AddRow(new()
            {
                [0] = ("TỔNG CỘNG", OStyle.TotalCenter),
                [1] = (tongDon, OStyle.IntegerTotal),
                [2] = (tongHang, OStyle.IntegerTotal),
                [3] = ((double)vm.DoanhThuCaNam, OStyle.MoneyTotal),
                [4] = (1d, OStyle.PercentTotal),
                [5] = ((double)vm.DoanhThuCaNam, OStyle.MoneyTotal),
                [6] = ((double)tbDon, OStyle.MoneyTotal),
                [7] = (tongDonTra, OStyle.IntegerTotal),
                [8] = (tongHangTra, OStyle.IntegerTotal),
                [9] = ((double)vm.TienHoanCaNam, OStyle.MoneyTotal)
            });

            b.GhiChuNguon("Cơ sở dữ liệu bán hàng nội bộ, số liệu chốt đến thời điểm xuất file.");

            // Biểu đồ nằm ngay dưới bảng, phía trên khối chữ ký.
            ThemBieuDoDoanhThu(b, "BIỂU ĐỒ DOANH THU NĂM " + vm.Nam, dongDau, dongCuoi,
                vm.DoanhThuThang.Select(t => $"Tháng {t.Thang}").ToList(),
                vm.DoanhThuThang.Select(t => (double)t.DoanhThu).ToList(),
                $"Tỷ trọng doanh thu theo tháng · năm {vm.Nam}",
                $"Doanh thu theo tháng · năm {vm.Nam}");

            b.ChuKy("NGƯỜI LẬP BÁO CÁO", "QUẢN LÝ");

            return b.ThanhSheet();
        }

        /// <summary>
        /// Đặt 2 biểu đồ cạnh nhau ngay dưới bảng số liệu: biểu đồ tròn thể hiện
        /// tỷ trọng doanh thu từng tháng, biểu đồ đường thể hiện xu hướng doanh thu.
        /// Dữ liệu trỏ vào chính các ô của bảng nên sửa số trong Excel là biểu đồ đổi theo.
        /// </summary>
        /// <param name="b">Builder của sheet đang dựng</param>
        /// <param name="tieuDe">Tiêu đề chung in phía trên 2 biểu đồ</param>
        /// <param name="dongDau">Dòng đầu tiên của bảng số liệu (0-based)</param>
        /// <param name="dongCuoi">Dòng cuối cùng của bảng số liệu (0-based)</param>
        /// <param name="nhan">Nhãn trục hoành / chú giải</param>
        /// <param name="giaTri">Giá trị doanh thu theo đúng thứ tự dòng của bảng</param>
        private static void ThemBieuDoDoanhThu(ExcelReportBuilder b, string tieuDe, int dongDau, int dongCuoi,
            List<string> nhan, List<double> giaTri, string tieuDeTron, string tieuDeDuong)
        {
            b.Empty(2);
            b.AddRow(new() { [0] = (tieuDe, OStyle.BoldLeft) });
            b.Merge($"A{b.DongHienTai}:{b.Col(Math.Min(b.SoCot - 1, 9))}{b.DongHienTai}");
            b.Empty();

            // Chừa 22 dòng cho biểu đồ để phần chữ ký/ghi chú (nếu in) không bị đè.
            int dongAnh = b.DongHienTai;
            b.ChuaChoBieuDo(22);

            // Cột 0 = nhãn tháng, cột 3 = doanh thu (đúng bố cục bảng tổng hợp).
            const int cotNhan = 0;
            const int cotGiaTri = 3;
            int soCotMoiBieuDo = Math.Max(4, b.SoCot / 2);

            b.ThemBieuDo(new OChart
            {
                Kind = OChartKind.Pie,
                Title = tieuDeTron,
                SeriesName = "Doanh thu",
                CatCol = cotNhan,
                ValCol = cotGiaTri,
                FirstRow = dongDau,
                LastRow = dongCuoi,
                FromRow = dongAnh,
                ToRow = dongAnh + 20,
                FromCol = 0,
                ToCol = soCotMoiBieuDo - 1,
                Categories = nhan,
                Values = giaTri,
                NumberFormat = "#,##0"
            });

            b.ThemBieuDo(new OChart
            {
                Kind = OChartKind.Line,
                Title = tieuDeDuong,
                SeriesName = "Doanh thu",
                CatCol = cotNhan,
                ValCol = cotGiaTri,
                FirstRow = dongDau,
                LastRow = dongCuoi,
                FromRow = dongAnh,
                ToRow = dongAnh + 20,
                FromCol = soCotMoiBieuDo,
                ToCol = Math.Min(b.SoCot - 1, soCotMoiBieuDo * 2 - 1),
                Categories = nhan,
                Values = giaTri,
                NumberFormat = "#,##0"
            });
        }

        // =====================================================================
        //  SHEET TỔNG HỢP QUÝ — 3 tháng của quý + 1 dòng tổng hợp quý ở cuối
        // =====================================================================
        private static OSheet DungTongHopQuy(BaoCaoVm vm, int quy)
        {
            int thangDau = (quy - 1) * 3 + 1;
            int thangCuoi = thangDau + 2;
            var cacThang = vm.DoanhThuThang
                .Where(t => t.Thang >= thangDau && t.Thang <= thangCuoi)
                .OrderBy(t => t.Thang)
                .ToList();

            var b = new ExcelReportBuilder(new double[] { 15, 12, 17, 15, 13, 17, 14, 10, 10, 16 }, "VNĐ")
            {
                TenSheet = $"Tổng hợp quý {quy} năm {vm.Nam}"
            };

            var tongDon = cacThang.Sum(x => x.SoDon);
            var tongHang = cacThang.Sum(x => x.TongSoHang);
            var tongDoanhThu = cacThang.Sum(x => x.DoanhThu);
            var tongDonTra = vm.TraHangThang
                .Where(x => x.Thang >= thangDau && x.Thang <= thangCuoi).Sum(x => x.SoDonTra);
            var tongHangTra = vm.TraHangThang
                .Where(x => x.Thang >= thangDau && x.Thang <= thangCuoi).Sum(x => x.SoLuongTra);
            var tongTienHoan = vm.TraHangThang
                .Where(x => x.Thang >= thangDau && x.Thang <= thangCuoi).Sum(x => x.TienHoan);
            var tbDon = tongDon > 0 ? tongDoanhThu / tongDon : 0m;

            b.TieuDeHanhChinh(
                $"BÁO CÁO TỔNG HỢP KINH DOANH QUÝ {quy} NĂM {vm.Nam}",
                ("Kỳ báo cáo", $"Quý {quy}/{vm.Nam} (tháng {thangDau} - {thangCuoi})"),
                ("Tổng doanh thu", tongDoanhThu.ToString("N0", Vi) + " đ"),
                ("Tổng số đơn", tongDon.ToString("N0", Vi) + " đơn"),
                ("Tổng số hàng", tongHang.ToString("N0", Vi) + " sản phẩm"),
                ("Doanh thu bình quân/đơn", tbDon.ToString("N0", Vi) + " đ"),
                ("Tổng đơn trả", tongDonTra.ToString("N0", Vi) + " đơn"),
                ("Tiền hoàn khách", tongTienHoan.ToString("N0", Vi) + " đ"));

            b.AddRow(new() { [0] = ($"Bảng tổng hợp quý {quy} năm {vm.Nam}", OStyle.BoldLeft) });
            b.Merge($"A{b.DongHienTai}:{b.Col(b.SoCot - 1)}{b.DongHienTai}");
            b.Empty();
            b.Header(new[] { "Tháng", "Số đơn", "Tổng số hàng", "Doanh thu", "Tỷ trọng", "Lũy kế", "TB/đơn", "Đơn trả", "SL trả", "Tiền hoàn" });

            int dongDauBang = b.DongHienTai;
            decimal luyKe = 0;
            foreach (var t in cacThang)
            {
                luyKe += t.DoanhThu;
                var tyTrong = tongDoanhThu > 0 ? Math.Round(t.DoanhThu / tongDoanhThu * 100, 1) : 0m;
                var tra = vm.TraHangThang.FirstOrDefault(x => x.Thang == t.Thang);
                b.AddRow(new()
                {
                    [0] = ($"Tháng {t.Thang}", OStyle.TextCenter),
                    [1] = (t.SoDon, OStyle.Integer),
                    [2] = (t.TongSoHang, OStyle.Integer),
                    [3] = ((double)t.DoanhThu, OStyle.Money),
                    [4] = ((double)(tyTrong / 100m), OStyle.Percent),
                    [5] = ((double)luyKe, OStyle.Money),
                    [6] = (t.SoDon > 0 ? (double)(t.DoanhThu / t.SoDon) : 0d, OStyle.Money),
                    [7] = (tra?.SoDonTra ?? 0, OStyle.Integer),
                    [8] = (tra?.SoLuongTra ?? 0, OStyle.Integer),
                    [9] = ((double)(tra?.TienHoan ?? 0m), OStyle.Money)
                });
            }
            int dongCuoiBang = b.DongHienTai - 1;

            // Dòng tổng hợp quý nằm ở cuối bảng, cộng lại đúng 3 tháng bên trên.
            b.AddRow(new()
            {
                [0] = ($"Quý {quy}", OStyle.TotalCenter),
                [1] = (tongDon, OStyle.IntegerTotal),
                [2] = (tongHang, OStyle.IntegerTotal),
                [3] = ((double)tongDoanhThu, OStyle.MoneyTotal),
                [4] = (1d, OStyle.PercentTotal),
                [5] = ((double)tongDoanhThu, OStyle.MoneyTotal),
                [6] = ((double)tbDon, OStyle.MoneyTotal),
                [7] = (tongDonTra, OStyle.IntegerTotal),
                [8] = (tongHangTra, OStyle.IntegerTotal),
                [9] = ((double)tongTienHoan, OStyle.MoneyTotal)
            });

            b.GhiChuNguon("Cơ sở dữ liệu bán hàng nội bộ, số liệu chốt đến thời điểm xuất file.");

            ThemBieuDoDoanhThu(b, $"BIỂU ĐỒ DOANH THU QUÝ {quy} NĂM {vm.Nam}", dongDauBang, dongCuoiBang,
                cacThang.Select(t => $"Tháng {t.Thang}").ToList(),
                cacThang.Select(t => (double)t.DoanhThu).ToList(),
                $"Tỷ trọng doanh thu theo tháng · quý {quy}/{vm.Nam}",
                $"Doanh thu theo tháng · quý {quy}/{vm.Nam}");

            b.ChuKy("NGƯỜI LẬP BÁO CÁO", "QUẢN LÝ");

            return b.ThanhSheet();
        }

        // =====================================================================
        //  SHEET 2 — CHI TIẾT THÁNG ĐANG CHỌN
        // =====================================================================
        private static OSheet DungChiTietThang(BaoCaoVm vm, int thang)
        {
            var b = new ExcelReportBuilder(new double[] { 5, 16, 30, 14, 17, 16, 20, 9, 15, 14 }, "VNĐ")
            {
                TenSheet = $"Chi tiết tháng {thang}"
            };

            var dsDon = vm.DonHangChiTiet;
            var donHoanTat = dsDon.Where(x => x.TrangThai == "Hoàn tất").ToList();
            var tongHang = dsDon.Sum(x => x.SoLuong);
            var tongTien = dsDon.Sum(x => x.ThanhTien);
            var hangHoanTat = donHoanTat.Sum(x => x.SoLuong);
            var tienHoanTat = donHoanTat.Sum(x => x.ThanhTien);

            b.TieuDeHanhChinh(
                $"CHI TIẾT ĐƠN HÀNG THÁNG {thang}/{vm.Nam}",
                ("Kỳ báo cáo", $"Tháng {thang}/{vm.Nam}"),
                ("Số đơn phát sinh", dsDon.Count.ToString("N0", Vi) + " đơn"),
                ("Số đơn hoàn tất", donHoanTat.Count.ToString("N0", Vi) + " đơn"),
                ("Tổng số hàng (đơn hoàn tất)", hangHoanTat.ToString("N0", Vi) + " sản phẩm"),
                ("Tổng thanh toán (đơn hoàn tất)", tienHoanTat.ToString("N0", Vi) + " đ"));

            b.AddRow(new() { [0] = ($"Danh sách đơn hàng tháng {thang}/{vm.Nam}", OStyle.BoldLeft) });
            b.Merge($"A{b.DongHienTai}:{b.Col(b.SoCot - 1)}{b.DongHienTai}");
            b.Empty();
            b.Header(new[] { "STT", "Mã đơn", "Khách hàng", "Điện thoại", "Ngày đặt", "Hình thức", "Nhân viên", "SL", "Thanh tiền", "Trạng thái" });

            int stt = 1;
            foreach (var d in dsDon)
            {
                b.AddRow(new()
                {
                    [0] = ((stt++).ToString(), OStyle.TextCenter),
                    [1] = (d.MaCodeDonHang, OStyle.TextCenter),
                    [2] = (d.KhachHang, OStyle.TextLeft),
                    [3] = (d.DienThoai, OStyle.TextCenter),
                    [4] = (d.NgayDat.ToString("dd/MM/yyyy HH:mm"), OStyle.TextCenter),
                    [5] = (d.HinhThuc, OStyle.TextCenter),
                    [6] = (d.NhanVien, OStyle.TextLeft),
                    [7] = (d.SoLuong, OStyle.Integer),
                    [8] = ((double)d.ThanhTien, OStyle.MoneyBold),
                    [9] = (d.TrangThai, OStyle.TextCenter)
                });
            }

            if (dsDon.Count == 0)
            {
                b.AddRow(new() { [0] = ($"Không có đơn hàng nào trong tháng {thang}/{vm.Nam}.", OStyle.TextCenter) });
            }
            else
            {
                b.AddRow(new()
                {
                    [0] = ("TỔNG CỘNG", OStyle.TotalCenter),
                    [2] = ($"{dsDon.Count} đơn · {donHoanTat.Count} đơn hoàn tất", OStyle.TotalLeft),
                    [3] = ("", OStyle.TotalCenter),
                    [4] = ("", OStyle.TotalCenter),
                    [5] = ("", OStyle.TotalCenter),
                    [6] = ("", OStyle.TotalLeft),
                    [7] = (tongHang, OStyle.IntegerTotal),
                    [8] = ((double)tongTien, OStyle.MoneyTotal),
                    [9] = ("", OStyle.TotalCenter)
                });
                b.Merge($"A{b.DongHienTai}:B{b.DongHienTai}");

                b.AddRow(new()
                {
                    [0] = ($"Ghi chú: sheet Tổng hợp 12 tháng chỉ tính đơn Hoàn tất — tháng {thang}: "
                           + $"{donHoanTat.Count} đơn / {hangHoanTat} SP / {tienHoanTat.ToString("N0", Vi)} đ.", OStyle.Meta)
                });
                b.Merge($"A{b.DongHienTai}:{b.Col(b.SoCot - 1)}{b.DongHienTai}");
            }

            if (vm.PhieuNhapChiTiet.Count > 0)
            {
                b.Empty(2);
                b.AddRow(new() { [0] = ($"Phiếu nhập kho tháng {thang}/{vm.Nam}", OStyle.BoldLeft) });
                b.Merge($"A{b.DongHienTai}:{b.Col(b.SoCot - 1)}{b.DongHienTai}");
                b.Empty();
                b.Header(new[] { "STT", "Mã phiếu", "Nhà cung cấp", "Số dòng", "Ngày nhập", "Người tạo", "SL", "Giá trị nhập", "Trạng thái" });

                int sttP = 1;
                foreach (var p in vm.PhieuNhapChiTiet)
                {
                    b.AddRow(new()
                    {
                        [0] = ((sttP++).ToString(), OStyle.TextCenter),
                        [1] = (p.MaCodePhieuNhap, OStyle.TextCenter),
                        [2] = (p.NhaCungCap, OStyle.TextLeft),
                        [3] = (p.SoDong, OStyle.Integer),
                        [4] = (p.NgayNhap.ToString("dd/MM/yyyy HH:mm"), OStyle.TextCenter),
                        [5] = (p.NguoiTao, OStyle.TextLeft),
                        [6] = (p.SoLuong, OStyle.Integer),
                        [7] = ((double)p.TongTien, OStyle.MoneyBold),
                        [8] = (p.TrangThai, OStyle.TextCenter)
                    });
                }

                b.AddRow(new()
                {
                    [0] = ("TỔNG CỘNG", OStyle.TotalCenter),
                    [1] = ("", OStyle.TotalLeft),
                    [2] = ($"{vm.PhieuNhapChiTiet.Count} phiếu", OStyle.TotalLeft),
                    [3] = (vm.PhieuNhapChiTiet.Sum(x => x.SoDong), OStyle.IntegerTotal),
                    [4] = ("", OStyle.TotalCenter),
                    [5] = ("", OStyle.TotalLeft),
                    [6] = (vm.PhieuNhapChiTiet.Sum(x => x.SoLuong), OStyle.IntegerTotal),
                    [7] = ((double)vm.PhieuNhapChiTiet.Sum(x => x.TongTien), OStyle.MoneyTotal),
                    [8] = ("", OStyle.TotalCenter)
                });
                b.Merge($"A{b.DongHienTai}:B{b.DongHienTai}");
            }

            b.GhiChuNguon("Cơ sở dữ liệu bán hàng nội bộ, số liệu chốt đến thời điểm xuất file.");
            b.ChuKy("NGƯỜI LẬP BÁO CÁO", "QUẢN LÝ");
            return b.ThanhSheet();
        }

        // =====================================================================
        //  SHEET CHI TIẾT ĐƠN ĐẦY ĐỦ — mỗi dòng hàng của từng đơn kèm mọi thông tin
        // =====================================================================
        private static OSheet DungChiTietDonDayDu(BaoCaoVm vm, int thang)
        {
            var b = new ExcelReportBuilder(
                new double[] { 6, 16, 16, 24, 14, 34, 20, 12, 14, 14, 16, 28, 20, 7, 13, 13, 15, 24, 13, 12, 15, 26 },
                "VNĐ")
            {
                TenSheet = $"Chi tiết đơn đầy đủ T{thang}"
            };

            var dsDon = vm.DonHangChiTiet;
            var tongDon = dsDon.Count;
            var tongDong = dsDon.Sum(x => x.DongHangs.Count);
            var tongSl = dsDon.Sum(x => x.SoLuong);
            var tongHang = dsDon.Sum(x => x.TongHang);
            var tongGiam = dsDon.Sum(x => x.GiamGia);
            var tongShip = dsDon.Sum(x => x.PhiVanChuyen);
            var tongVat = dsDon.Sum(x => x.TienThueVat);
            var tongThu = dsDon.Sum(x => x.ThanhTien);
            var tongVon = dsDon.Sum(x => x.GiaVon);
            var tongLoi = dsDon.Sum(x => x.LoiNhuan);

            b.TieuDeHanhChinh(
                $"CHI TIẾT ĐẦY ĐỦ ĐƠN HÀNG THÁNG {thang}/{vm.Nam}",
                ("Kỳ báo cáo", $"Tháng {thang}/{vm.Nam}"),
                ("Số đơn", tongDon.ToString("N0", Vi) + " đơn"),
                ("Số dòng hàng", tongDong.ToString("N0", Vi) + " dòng"),
                ("Tổng số lượng", tongSl.ToString("N0", Vi) + " sản phẩm"),
                ("Tổng tiền hàng", tongHang.ToString("N0", Vi) + " đ"),
                ("Giảm giá", tongGiam.ToString("N0", Vi) + " đ"),
                ("Phí vận chuyển", tongShip.ToString("N0", Vi) + " đ"),
                ("Thuế VAT", tongVat.ToString("N0", Vi) + " đ"),
                ("Khách đã trả", tongThu.ToString("N0", Vi) + " đ"),
                ("Tổng giá vốn", tongVon.ToString("N0", Vi) + " đ"),
                ("Lợi nhuận gộp", tongLoi.ToString("N0", Vi) + " đ"));

            b.AddRow(new() { [0] = ($"Từng dòng hàng của {tongDon} đơn trong tháng {thang}/{vm.Nam}", OStyle.BoldLeft) });
            b.Merge($"A{b.DongHienTai}:{b.Col(b.SoCot - 1)}{b.DongHienTai}");
            b.Empty();
            b.Header(new[]
            {
                "STT", "Mã đơn", "Ngày đặt", "Khách hàng", "Điện thoại", "Địa chỉ giao", "Nhân viên",
                "Hình thức", "Trạng thái", "Thanh toán", "Mã SKU", "Sản phẩm", "Quy cách",
                "SL", "Đơn giá", "Giá vốn", "Thành tiền dòng", "Khuyến mãi",
                "Giảm giá đơn", "Phí ship", "Thuế VAT", "Khách trả", "Ghi chú"
            });

            int stt = 0;
            foreach (var d in dsDon)
            {
                stt++;
                if (d.DongHangs.Count == 0)
                {
                    // Đơn không còn dòng hàng (hiếm): vẫn in dòng tổng của đơn.
                    b.AddRow(new()
                    {
                        [0] = (stt.ToString(), OStyle.TextCenter),
                        [1] = (d.MaCodeDonHang, OStyle.TextCenter),
                        [2] = (d.NgayDat.ToString("dd/MM/yyyy HH:mm"), OStyle.TextCenter),
                        [3] = (d.KhachHang, OStyle.TextLeft),
                        [4] = (d.DienThoai, OStyle.TextCenter),
                        [5] = (d.DiaChi, OStyle.TextLeft),
                        [6] = (d.NhanVien, OStyle.TextLeft),
                        [7] = (d.HinhThuc, OStyle.TextCenter),
                        [8] = (d.TrangThai, OStyle.TextCenter),
                        [9] = (d.ThanhToan, OStyle.TextCenter),
                        [10] = ("—", OStyle.TextCenter),
                        [11] = ("(không có dòng hàng)", OStyle.TextLeft),
                        [12] = ("", OStyle.TextLeft),
                        [13] = (0, OStyle.Integer),
                        [14] = (0d, OStyle.Money),
                        [15] = (0d, OStyle.Money),
                        [16] = (0d, OStyle.Money),
                        [17] = (d.KhuyenMai, OStyle.TextLeft),
                        [18] = ((double)d.GiamGia, OStyle.Money),
                        [19] = ((double)d.PhiVanChuyen, OStyle.Money),
                        [20] = ((double)d.TienThueVat, OStyle.Money),
                        [21] = ((double)d.ThanhTien, OStyle.MoneyBold),
                        [22] = (d.GhiChu, OStyle.TextLeft)
                    });
                    continue;
                }

                for (int i = 0; i < d.DongHangs.Count; i++)
                {
                    var h = d.DongHangs[i];
                    bool dongDau = i == 0;
                    var ten = h.LaHangTang ? h.TenSanPham + " (hàng tặng)" : h.TenSanPham;
                    b.AddRow(new()
                    {
                        [0] = (dongDau ? stt.ToString() : "", OStyle.TextCenter),
                        [1] = (dongDau ? d.MaCodeDonHang : "", OStyle.TextCenter),
                        [2] = (dongDau ? d.NgayDat.ToString("dd/MM/yyyy HH:mm") : "", OStyle.TextCenter),
                        [3] = (dongDau ? d.KhachHang : "", OStyle.TextLeft),
                        [4] = (dongDau ? d.DienThoai : "", OStyle.TextCenter),
                        [5] = (dongDau ? d.DiaChi : "", OStyle.TextLeft),
                        [6] = (dongDau ? d.NhanVien : "", OStyle.TextLeft),
                        [7] = (dongDau ? d.HinhThuc : "", OStyle.TextCenter),
                        [8] = (dongDau ? d.TrangThai : "", OStyle.TextCenter),
                        [9] = (dongDau ? d.ThanhToan : "", OStyle.TextCenter),
                        [10] = (h.MaCodeSku, OStyle.TextCenter),
                        [11] = (ten, OStyle.TextLeft),
                        [12] = (h.QuyCach, OStyle.TextLeft),
                        [13] = (h.SoLuong, OStyle.Integer),
                        [14] = ((double)h.DonGia, OStyle.Money),
                        [15] = ((double)h.GiaVon, OStyle.Money),
                        [16] = ((double)h.ThanhTienDong, OStyle.MoneyBold),
                        [17] = (dongDau ? d.KhuyenMai : "", OStyle.TextLeft),
                        [18] = (dongDau ? (double)d.GiamGia : 0d, OStyle.Money),
                        [19] = (dongDau ? (double)d.PhiVanChuyen : 0d, OStyle.Money),
                        [20] = (dongDau ? (double)d.TienThueVat : 0d, OStyle.Money),
                        // "Khách trả" là số tiền của cả đơn nên chỉ ghi ở dòng đầu.
                        [21] = (dongDau ? (double)d.ThanhTien : 0d, OStyle.MoneyBold),
                        [22] = (dongDau ? d.GhiChu : "", OStyle.TextLeft)
                    });
                }
            }

            b.AddRow(new()
            {
                [0] = ("TỔNG CỘNG", OStyle.TotalCenter),
                [1] = ($"{tongDon} đơn", OStyle.TotalLeft),
                [3] = ($"{tongDong} dòng hàng", OStyle.TotalLeft),
                [13] = (tongSl, OStyle.IntegerTotal),
                [16] = ((double)dsDon.Sum(x => x.DongHangs.Sum(h => h.ThanhTienDong)), OStyle.MoneyTotal),
                [18] = ((double)tongGiam, OStyle.MoneyTotal),
                [19] = ((double)tongShip, OStyle.MoneyTotal),
                [20] = ((double)tongVat, OStyle.MoneyTotal),
                [21] = ((double)tongThu, OStyle.MoneyTotal)
            });
            b.Merge($"A{b.DongHienTai}:B{b.DongHienTai}");

            b.AddRow(new()
            {
                [0] = ($"Tổng giá vốn {tongVon.ToString("N0", Vi)} đ · Lợi nhuận gộp {tongLoi.ToString("N0", Vi)} đ "
                       + "(= khách trả − phí ship − giá vốn). Hàng tặng vẫn tính giá vốn và trừ tồn kho.", OStyle.Meta)
            });
            b.Merge($"A{b.DongHienTai}:{b.Col(b.SoCot - 1)}{b.DongHienTai}");

            b.GhiChuNguon("Cơ sở dữ liệu bán hàng nội bộ, số liệu chốt đến thời điểm xuất file.");
            b.ChuKy("NGƯỜI LẬP BÁO CÁO", "QUẢN LÝ");
            return b.ThanhSheet();
        }

        // =====================================================================
        //  SHEET CHI TIẾT TRẢ HÀNG — danh sách đơn đã trả của tháng đang chọn
        // =====================================================================
        private static OSheet DungChiTietTraThang(BaoCaoVm vm, int thang)
        {
            var b = new ExcelReportBuilder(new double[] { 5, 16, 26, 14, 16, 15, 9, 15, 34 }, "VNĐ")
            {
                TenSheet = $"Trả hàng tháng {thang}"
            };

            var dsTra = vm.DonTraChiTiet;
            var tongSl = dsTra.Sum(x => x.SoLuong);
            var tongTien = dsTra.Sum(x => x.TienHoan);

            b.TieuDeHanhChinh(
                $"DANH SÁCH ĐƠN TRẢ HÀNG THÁNG {thang}/{vm.Nam}",
                ("Kỳ báo cáo", $"Tháng {thang}/{vm.Nam}"),
                ("Số đơn trả", dsTra.Count.ToString("N0", Vi) + " đơn"),
                ("Tổng số hàng trả", tongSl.ToString("N0", Vi) + " sản phẩm"),
                ("Tổng tiền hoàn khách", tongTien.ToString("N0", Vi) + " đ"));

            b.AddRow(new() { [0] = ($"Đơn trả hàng tháng {thang}/{vm.Nam}", OStyle.BoldLeft) });
            b.Merge($"A{b.DongHienTai}:{b.Col(b.SoCot - 1)}{b.DongHienTai}");
            b.Empty();
            b.Header(new[] { "STT", "Mã đơn", "Khách hàng", "Điện thoại", "Ngày trả", "Nhân viên", "SL", "Tiền hoàn", "Lý do trả" });

            int stt = 1;
            foreach (var d in dsTra)
            {
                b.AddRow(new()
                {
                    [0] = ((stt++).ToString(), OStyle.TextCenter),
                    [1] = (d.MaCodeDonHang, OStyle.TextCenter),
                    [2] = (d.KhachHang, OStyle.TextLeft),
                    [3] = (d.DienThoai, OStyle.TextCenter),
                    [4] = (d.NgayTra.ToString("dd/MM/yyyy HH:mm"), OStyle.TextCenter),
                    [5] = (d.NhanVien, OStyle.TextLeft),
                    [6] = (d.SoLuong, OStyle.Integer),
                    [7] = ((double)d.TienHoan, OStyle.MoneyBold),
                    [8] = (d.LyDoTra, OStyle.TextLeft)
                });
            }

            if (dsTra.Count == 0)
            {
                b.AddRow(new() { [0] = ($"Không có đơn trả hàng nào trong tháng {thang}/{vm.Nam}.", OStyle.TextCenter) });
                b.Merge($"A{b.DongHienTai}:{b.Col(b.SoCot - 1)}{b.DongHienTai}");
            }
            else
            {
                b.AddRow(new()
                {
                    [0] = ("TỔNG CỘNG", OStyle.TotalCenter),
                    [1] = ("", OStyle.TotalLeft),
                    [2] = ($"{dsTra.Count} đơn trả", OStyle.TotalLeft),
                    [3] = ("", OStyle.TotalCenter),
                    [4] = ("", OStyle.TotalCenter),
                    [5] = ("", OStyle.TotalLeft),
                    [6] = (tongSl, OStyle.IntegerTotal),
                    [7] = ((double)tongTien, OStyle.MoneyTotal),
                    [8] = ("", OStyle.TotalCenter)
                });
                b.Merge($"A{b.DongHienTai}:B{b.DongHienTai}");
            }

            b.GhiChuNguon("Cơ sở dữ liệu bán hàng nội bộ, số liệu chốt đến thời điểm xuất file.");
            b.ChuKy("NGƯỜI LẬP BÁO CÁO", "QUẢN LÝ");
            return b.ThanhSheet();
        }
    }
}
