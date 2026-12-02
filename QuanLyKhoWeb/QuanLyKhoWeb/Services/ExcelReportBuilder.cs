using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace QuanLyKhoWeb.Services
{
    public enum OStyle
    {
        Normal = 0,
        Title = 1,
        Agency = 2,
        Meta = 3,
        Header = 4,
        TextLeft = 5,
        Number = 6,
        NumberBold = 7,
        TextCenter = 8,
        CenterBold = 9,
        TotalLeft = 10,
        TotalNumber = 11,
        TotalCenter = 12,
        BoldLeft = 13,
        MetaRight = 14,
        AgencyRight = 15,

        // Kiểu SỐ THẬT: ô chứa <v> số, định dạng bằng numFmt để Excel tính toán được.
        Money = 16,          // #,##0 ; âm trong ngoặc ; 0 thành "-"
        MoneyBold = 17,
        MoneyTotal = 18,
        Percent = 19,        // 0.0% (giá trị lưu dạng phân số)
        PercentBold = 20,
        PercentTotal = 21,
        Integer = 22,
        IntegerBold = 23,
        IntegerTotal = 24,
        MetaLeft = 25,       // ghi chú in nghiêng canh trái (dưới ô chữ ký)
        BoldRight = 26,      // nhãn đậm canh phải (khối thông tin nửa phải)
        TextPlain = 27,      // chữ thường không khung (giá trị trong khối thông tin, tên người ký)
        CenterBoldPlain = 28, // tiêu đề ô chữ ký: đậm, canh giữa, không khung
        QuocHieu = 1,         // quốc hiệu canh giữa, đậm 14 (dùng chung kiểu với tiêu đề báo cáo)
        KhauHieu = 29         // khẩu hiệu canh giữa, đậm nghiêng 13
    }

    public sealed class OCell
    {
        /// <summary>Giá trị dạng chuỗi (dùng cho ô chữ).</summary>
        public string Value { get; }

        /// <summary>Giá trị số thật (dùng cho ô số/tiền/phần trăm). Null nếu là ô chữ.</summary>
        public double? Number { get; }

        public OStyle Style { get; }

        public OCell(string value, OStyle style)
        {
            Value = value ?? "";
            Style = style;
        }

        public OCell(double number, OStyle style)
        {
            Value = "";
            Number = number;
            Style = style;
        }
    }

    public sealed class ORow
    {
        public int Index { get; }
        public int? Height { get; set; }
        public Dictionary<int, OCell> Cells { get; }

        public ORow(int index, Dictionary<int, OCell> cells)
        {
            Index = index;
            Cells = cells;
        }

        public static ORow Empty(int index) => new(index, new Dictionary<int, OCell>());
    }

    /// <summary>Một trang tính đã dựng xong, chờ ghi vào workbook.</summary>
    public sealed class OSheet
    {
        public string Ten { get; set; } = "BaoCao";
        public List<ORow> Rows { get; set; } = new();
        public List<double> Widths { get; set; } = new();
        public List<string> Merges { get; set; } = new();
        public List<OChart> Charts { get; set; } = new();
    }

    public enum OChartKind
    {
        Pie,
        Line
    }

    /// <summary>
    /// Biểu đồ tròn/đường neo trong sheet. Dữ liệu trỏ thẳng vào ô của sheet
    /// (kèm cache) nên mở bằng Excel vẫn xem và sửa được.
    /// </summary>
    public sealed class OChart
    {
        public OChartKind Kind { get; set; }
        public string Title { get; set; } = "";
        public string SeriesName { get; set; } = "";
        public string SheetName { get; set; } = "";

        /// <summary>Cột chứa nhãn và cột chứa giá trị (0-based).</summary>
        public int CatCol { get; set; }
        public int ValCol { get; set; }

        /// <summary>Dải dòng dữ liệu (0-based, tính cả hai đầu).</summary>
        public int FirstRow { get; set; }
        public int LastRow { get; set; }

        /// <summary>Vùng neo biểu đồ trên sheet (0-based).</summary>
        public int FromRow { get; set; }
        public int ToRow { get; set; }
        public int FromCol { get; set; }
        public int ToCol { get; set; }

        public IReadOnlyList<string> Categories { get; set; } = Array.Empty<string>();
        public IReadOnlyList<double> Values { get; set; } = Array.Empty<double>();
        public string NumberFormat { get; set; } = "#,##0";
    }

    /// <summary>
    /// Bộ dựng file Excel .xlsx (OOXML) dùng chung cho các trang báo cáo:
    /// tiêu đề hành chính, bảng kẻ khung, dòng tổng cộng và hai ô chữ ký.
    /// Không dùng thư viện ngoài, không dùng HTML giả .xls.
    /// </summary>
    public class ExcelReportBuilder
    {
        public static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

        private readonly List<ORow> _rows = new();
        private readonly List<string> _merges = new();
        private readonly List<OChart> _charts = new();
        private readonly List<double> _widths;
        private readonly int _soCot;
        private readonly int _kyTrai;
        private readonly string _donVi;
        private int _r;

        public string TenSheet { get; set; } = "BaoCao";

        public ExcelReportBuilder(IEnumerable<double> widths, string donVi = "VNĐ")
        {
            _widths = widths.ToList();
            _soCot = Math.Max(1, _widths.Count);
            _kyTrai = Math.Max(1, (int)Math.Floor(_soCot * 0.42));
            _donVi = donVi;
        }

        public int SoCot => _soCot;
        public int DongHienTai => _r;

        // ---------------------------------------------------------------- ghi ô

        /// <summary>Ghi một dòng với các ô dạng (chữ, kiểu) hoặc (số, kiểu).</summary>
        public void AddRow(Dictionary<int, (object? v, OStyle s)> cells, int? height = null)
        {
            var d = new Dictionary<int, OCell>();
            foreach (var kv in cells)
            {
                var (v, style) = kv.Value;
                d[kv.Key] = v switch
                {
                    null => new OCell("", style),
                    string str => new OCell(str, style),
                    int i => new OCell((double)i, style),
                    long l => new OCell((double)l, style),
                    decimal m => new OCell((double)m, style),
                    double db => new OCell(db, style),
                    float f => new OCell((double)f, style),
                    _ => new OCell(v.ToString() ?? "", style)
                };
            }
            _rows.Add(new ORow(_r, d) { Height = height });
            _r++;
        }

        public void AddCells(Dictionary<int, OCell> cells, int? height = null)
        {
            _rows.Add(new ORow(_r, cells) { Height = height });
            _r++;
        }

        public void Empty(int soDong = 1)
        {
            for (int i = 0; i < soDong; i++) _rows.Add(ORow.Empty(_r++));
        }

        public void Header(string[] ten)
        {
            var d = new Dictionary<int, OCell>();
            for (int i = 0; i < ten.Length; i++) d[i] = new OCell(ten[i], OStyle.Header);
            _rows.Add(new ORow(_r++, d) { Height = 34 });
        }

        public void Merge(string refRange) => _merges.Add(refRange);

        public string Col(int i)
        {
            var s = "";
            i++;
            while (i > 0)
            {
                var m = (i - 1) % 26;
                s = (char)('A' + m) + s;
                i = (i - 1) / 26;
            }
            return s;
        }

        // ---------------------------------------------------------------- phần đầu báo cáo
        /// <param name="tieuDe">Tiêu đề lớn</param>
        /// <param name="thongTinPhamVi">Các cặp nhãn/giá trị, xếp 2 cột: lẻ bên trái, chẵn bên phải</param>
        public void TieuDeHanhChinh(string tieuDe, params (string nhan, string giaTri)[] thongTinPhamVi)
        {
            int cotPhai = CotKhoiPhai;

            // Khối đầu: quốc hiệu và khẩu hiệu canh giữa toàn bảng, cỡ chữ lớn hơn phần thân.
            AddRow(new() { [0] = ("CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", OStyle.QuocHieu) }, 26);
            Merge($"A{_r}:{Col(_soCot - 1)}{_r}");

            AddRow(new() { [0] = ("Độc lập - Tự do - Hạnh phúc", OStyle.KhauHieu) }, 24);
            Merge($"A{_r}:{Col(_soCot - 1)}{_r}");

            Empty();

            // Tiêu đề báo cáo canh giữa toàn bảng
            AddRow(new() { [0] = (tieuDe, OStyle.Title) }, 30);
            Merge($"A{_r}:{Col(_soCot - 1)}{_r}");

            var ngayXuat = DateTime.Now.ToString("HH:mm 'ngày' dd/MM/yyyy", Vi);
            AddRow(new() { [0] = ($"(Thời điểm xuất file: {ngayXuat}  •  Đơn vị tính: {_donVi})", OStyle.Meta) });
            Merge($"A{_r}:{Col(_soCot - 1)}{_r}");

            Empty();

            // Khối thông tin: mỗi dòng 2 cặp "nhãn: giá trị" song song (nửa trái / nửa phải).
            // Bề rộng nhãn lấy theo nhãn dài nhất của từng cột để không nhãn nào bị xuống dòng.
            int nhanDaiNhatTrai = 0, nhanDaiNhatPhai = 0;
            for (int i = 0; i < thongTinPhamVi.Length; i++)
            {
                if (i % 2 == 0) nhanDaiNhatTrai = Math.Max(nhanDaiNhatTrai, thongTinPhamVi[i].nhan.Length);
                else nhanDaiNhatPhai = Math.Max(nhanDaiNhatPhai, thongTinPhamVi[i].nhan.Length);
            }

            var trai = ChiaO(0, cotPhai - 1, nhanDaiNhatTrai);
            var phai = ChiaO(cotPhai, _soCot - 1, nhanDaiNhatPhai);
            bool coNuaTrai = trai.HasValue;
            bool coNuaPhai = phai.HasValue;

            void Noi(int tu, int den)
            {
                if (den > tu) Merge($"{Col(tu)}{_r}:{Col(den)}{_r}");
            }

            for (int i = 0; i < thongTinPhamVi.Length; i += 2)
            {
                var o = new Dictionary<int, (object?, OStyle)>();
                if (coNuaTrai)
                {
                    o[trai!.Value.nhanTu] = (thongTinPhamVi[i].nhan + ":", OStyle.BoldLeft);
                    o[trai.Value.giaTriTu] = (thongTinPhamVi[i].giaTri, OStyle.TextPlain);
                }
                else
                {
                    o[0] = (thongTinPhamVi[i].nhan + ": " + thongTinPhamVi[i].giaTri, OStyle.BoldLeft);
                }

                bool coCapPhai = coNuaPhai && i + 1 < thongTinPhamVi.Length;
                if (coCapPhai)
                {
                    o[phai!.Value.nhanTu] = (thongTinPhamVi[i + 1].nhan + ":", OStyle.BoldRight);
                    o[phai.Value.giaTriTu] = (thongTinPhamVi[i + 1].giaTri, OStyle.TextPlain);
                }
                AddRow(o);

                if (coNuaTrai)
                {
                    Noi(trai!.Value.nhanTu, trai.Value.nhanDen);
                    Noi(trai.Value.giaTriTu, coCapPhai ? cotPhai - 1 : _soCot - 1);
                }
                else if (_soCot > 1)
                {
                    Noi(0, _soCot - 1);
                }
                if (coCapPhai)
                {
                    Noi(phai!.Value.nhanTu, phai.Value.nhanDen);
                    Noi(phai.Value.giaTriTu, _soCot - 1);
                }
            }
            Empty(2);
        }

        // Tách một dải cột thành ô nhãn và ô giá trị: ưu tiên đủ chỗ cho nhãn (theo số ký tự),
        // nhưng vẫn giữ ô giá trị tối thiểu để số tiền không bị cắt.
        private (int nhanTu, int nhanDen, int giaTriTu, int giaTriDen)? ChiaO(int tu, int den, int soKyTuNhan)
        {
            if (den - tu < 1) return null;

            double tong = 0;
            for (int i = tu; i <= den; i++) tong += _widths[i];

            // 1 ký tự Times New Roman 10pt ~ 0.85 đơn vị bề rộng cột
            double canNhan = Math.Max(8, soKyTuNhan * 0.85 + 2);
            double gioiHan = tong * 0.55;
            double mucTieu = Math.Min(canNhan, gioiHan);
            mucTieu = Math.Max(mucTieu, tong * 0.3);

            double cong = 0;
            int cat = tu;
            for (int i = tu; i < den; i++)
            {
                cong += _widths[i];
                cat = i;
                if (cong >= mucTieu) break;
            }
            return (tu, cat, cat + 1, den);
        }

        // Cột bắt đầu khối phải (quốc hiệu, thông tin phụ) — khoảng 55% chiều rộng bảng
        private int CotKhoiPhai => Math.Max(1, Math.Min(_soCot - 2, (int)Math.Floor(_soCot * 0.55)));

        /// <summary>Ghi chú nguồn dữ liệu, in ngay dưới bảng số liệu.</summary>
        public void GhiChuNguon(string noiDung)
        {
            Empty();
            AddRow(new() { [0] = ("Nguồn: " + noiDung, OStyle.Meta) });
            Merge($"A{_r}:{Col(_soCot - 1)}{_r}");
        }

        // ---------------------------------------------------------------- phần cuối
        /// <summary>Hai ô chữ ký: người lập (trái) và người duyệt (phải), gộp ô để chữ không bị cắt.</summary>
        public void ChuKy(string benTraiNguoiLap = "NGƯỜI LẬP BÁO CÁO", string benPhai = "QUẢN LÝ KHO")
        {
            Empty(2);
            int cotPhai = Math.Min(_kyTrai, _soCot - 1);

            AddRow(new()
            {
                [0] = (benTraiNguoiLap, OStyle.CenterBoldPlain),
                [cotPhai] = (benPhai, OStyle.CenterBoldPlain)
            });
            if (_soCot > 1) Merge($"A{_r}:{Col(cotPhai - 1)}{_r}");
            Merge($"{Col(cotPhai)}{_r}:{Col(_soCot - 1)}{_r}");

            AddRow(new()
            {
                [0] = ("(Ký, ghi rõ họ tên)", OStyle.Meta),
                [cotPhai] = ("(Ký, đóng dấu)", OStyle.Meta)
            });
            if (_soCot > 1) Merge($"A{_r}:{Col(cotPhai - 1)}{_r}");
            Merge($"{Col(cotPhai)}{_r}:{Col(_soCot - 1)}{_r}");

            _rows.Add(new ORow(_r++, new Dictionary<int, OCell> { [0] = new("", OStyle.Normal) }) { Height = 70 });
        }

        public byte[] Build() => ExcelWriter.Ghi(new List<OSheet> { ThanhSheet() });

        /// <summary>Thêm một biểu đồ neo trên sheet hiện tại.</summary>
        public void ThemBieuDo(OChart bieuDo) => _charts.Add(bieuDo);

        /// <summary>Chừa dòng trống để biểu đồ không đè lên phần chữ ký/ghi chú phía dưới.</summary>
        public void ChuaChoBieuDo(int soDong) => Empty(soDong);

        /// <summary>Chuyển builder hiện tại thành một sheet để ghép vào workbook nhiều sheet.</summary>
        public OSheet ThanhSheet()
        {
            // Tên sheet tối đa 31 ký tự theo chuẩn Excel; biểu đồ phải dùng đúng tên này
            // trong công thức tham chiếu nên cắt ngay tại đây.
            var ten = string.IsNullOrWhiteSpace(TenSheet) ? "BaoCao" : TenSheet;
            if (ten.Length > 31) ten = ten.Substring(0, 31);
            foreach (var c in _charts) c.SheetName = ten;

            return new OSheet
            {
                Ten = ten,
                Rows = _rows,
                Widths = _widths,
                Merges = _merges,
                Charts = _charts
            };
        }
    }

    /// <summary>Ghi workbook OOXML tối giản: nhiều sheet + styles dùng chung.</summary>
    internal static class ExcelWriter
    {
        private const string Ns = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"";

        public static byte[] Ghi(IReadOnlyList<OSheet> dsSheet)
        {
            if (dsSheet == null || dsSheet.Count == 0)
                dsSheet = new List<OSheet> { new() };

            var sheetXmls = new List<string>();
            var extraParts = new List<(string Path, string Xml)>();
            var sheetRels = new Dictionary<int, string>();
            var chartOverrides = new StringBuilder();
            int drawingNo = 0, chartNo = 0;

            foreach (var sheet in dsSheet)
            {
                var sb = new StringBuilder();
                sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                sb.Append($"<worksheet {Ns} xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
                int soCot = Math.Max(1, sheet.Widths.Count);
                sb.Append($"<dimension ref=\"A1:{ColLetter(soCot - 1)}{Math.Max(1, sheet.Rows.Count)}\"/>");
                sb.Append($"<sheetViews><sheetView showGridLines=\"1\"{(sheetXmls.Count == 0 ? " tabSelected=\"1\"" : "")} workbookViewId=\"0\"/></sheetViews>");
                sb.Append("<sheetFormatPr defaultRowHeight=\"15\"/>");
                sb.Append("<cols>");
                for (int i = 0; i < sheet.Widths.Count; i++)
                    sb.Append($"<col min=\"{i + 1}\" max=\"{i + 1}\" width=\"{sheet.Widths[i].ToString(CultureInfo.InvariantCulture)}\" customWidth=\"1\"/>");
                sb.Append("</cols><sheetData>");

                foreach (var row in sheet.Rows)
                {
                    sb.Append($"<row r=\"{row.Index + 1}\"");
                    if (row.Height.HasValue) sb.Append($" ht=\"{row.Height}\" customHeight=\"1\"");
                    sb.Append('>');
                    foreach (var kv in row.Cells)
                    {
                        var reference = $"{ColLetter(kv.Key)}{row.Index + 1}";
                        var cell = kv.Value;

                        // Ô số: ghi <v> để Excel đọc được giá trị và tính toán.
                        if (cell.Number.HasValue)
                        {
                            var num = cell.Number.Value.ToString("0.##########", CultureInfo.InvariantCulture);
                            sb.Append($"<c r=\"{reference}\" s=\"{(int)cell.Style}\"><v>{num}</v></c>");
                            continue;
                        }

                        if (string.IsNullOrEmpty(cell.Value))
                        {
                            sb.Append($"<c r=\"{reference}\" s=\"{(int)cell.Style}\"/>");
                            continue;
                        }
                        sb.Append($"<c r=\"{reference}\" s=\"{(int)cell.Style}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{SecurityElement.Escape(cell.Value)}</t></is></c>");
                    }
                    sb.Append("</row>");
                }
                sb.Append("</sheetData>");

                if (sheet.Merges.Count > 0)
                {
                    sb.Append($"<mergeCells count=\"{sheet.Merges.Count}\">");
                    foreach (var m in sheet.Merges) sb.Append($"<mergeCell ref=\"{m}\"/>");
                    sb.Append("</mergeCells>");
                }

                sb.Append("<printOptions horizontalCentered=\"1\"/>");
                sb.Append("<pageMargins left=\"0.25\" right=\"0.25\" top=\"0.5\" bottom=\"0.5\" header=\"0.2\" footer=\"0.2\"/>");
                sb.Append("<pageSetup paperSize=\"9\" orientation=\"landscape\" fitToWidth=\"1\" fitToHeight=\"0\"/>");

                if (sheet.Charts.Count > 0)
                {
                    drawingNo++;
                    var dxml = new StringBuilder();
                    dxml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                    dxml.Append("<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\" ");
                    dxml.Append("xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" ");
                    dxml.Append("xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");

                    var drel = new StringBuilder();
                    drel.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
                    drel.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");

                    int relId = 1;
                    foreach (var chart in sheet.Charts)
                    {
                        chartNo++;
                        extraParts.Add(($"xl/charts/chart{chartNo}.xml", BieuDoXml(chart)));
                        drel.Append($"<Relationship Id=\"rId{relId}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/chart\" Target=\"../charts/chart{chartNo}.xml\"/>");
                        dxml.Append(NeoBieuDoXml(chart, relId, sheet));
                        chartOverrides.Append($"<Override PartName=\"/xl/charts/chart{chartNo}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawingml.chart+xml\"/>");
                        relId++;
                    }

                    dxml.Append("</xdr:wsDr>");
                    drel.Append("</Relationships>");

                    extraParts.Add(($"xl/drawings/drawing{drawingNo}.xml", dxml.ToString()));
                    extraParts.Add(($"xl/drawings/_rels/drawing{drawingNo}.xml.rels", drel.ToString()));
                    chartOverrides.Append($"<Override PartName=\"/xl/drawings/drawing{drawingNo}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawing+xml\"/>");

                    sheetRels[sheetXmls.Count] =
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                        $"<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing\" Target=\"../drawings/drawing{drawingNo}.xml\"/>" +
                        "</Relationships>";

                    sb.Append("<drawing r:id=\"rId1\"/>");
                }

                sb.Append("</worksheet>");

                sheetXmls.Add(sb.ToString());
            }

            var wb = new StringBuilder();
            wb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            wb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" ");
            wb.Append("xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            wb.Append("<sheets>");
            for (int i = 0; i < dsSheet.Count; i++)
            {
                var ten = string.IsNullOrWhiteSpace(dsSheet[i].Ten) ? $"Sheet{i + 1}" : dsSheet[i].Ten;
                if (ten.Length > 31) ten = ten.Substring(0, 31);
                wb.Append($"<sheet name=\"{SecurityElement.Escape(ten)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
            }
            wb.Append("</sheets></workbook>");
            var workbookXml = wb.ToString();

            var rel = new StringBuilder();
            rel.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            rel.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 0; i < dsSheet.Count; i++)
                rel.Append($"<Relationship Id=\"rId{i + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>");
            rel.Append($"<Relationship Id=\"rId{dsSheet.Count + 1}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            rel.Append("</Relationships>");
            var wbRel = rel.ToString();

            var ct = new StringBuilder();
            ct.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            ct.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            ct.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
            ct.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            ct.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
            for (int i = 0; i < dsSheet.Count; i++)
                ct.Append($"<Override PartName=\"/xl/worksheets/sheet{i + 1}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            ct.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
            ct.Append("<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>");
            ct.Append("<Override PartName=\"/docProps/app.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.extended-properties+xml\"/>");
            ct.Append(chartOverrides);
            ct.Append("</Types>");
            var contentTypes = ct.ToString();

            const string rootRels = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>" +
                "<Relationship Id=\"rId3\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties\" Target=\"docProps/app.xml\"/>" +
                "</Relationships>";
            var now = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");
            var core = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" " +
                "xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" " +
                "xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">" +
                $"<dc:title>{SecurityElement.Escape(dsSheet[0].Ten)}</dc:title><dc:creator>Sổ Kho</dc:creator>" +
                "<cp:lastModifiedBy>Sổ Kho</cp:lastModifiedBy>" +
                $"<dcterms:created xsi:type=\"dcterms:W3CDTF\">{now}</dcterms:created>" +
                $"<dcterms:modified xsi:type=\"dcterms:W3CDTF\">{now}</dcterms:modified></cp:coreProperties>";
            const string app = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\">" +
                "<Application>Microsoft Excel</Application></Properties>";

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
            {
                void Them(string path, string noiDung)
                {
                    var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
                    using var s = entry.Open();
                    using var w = new StreamWriter(s, new UTF8Encoding(false));
                    w.Write(noiDung);
                }
                Them("[Content_Types].xml", contentTypes);
                Them("_rels/.rels", rootRels);
                Them("docProps/core.xml", core);
                Them("docProps/app.xml", app);
                Them("xl/workbook.xml", workbookXml);
                Them("xl/_rels/workbook.xml.rels", wbRel);
                Them("xl/styles.xml", Styles);
                for (int i = 0; i < sheetXmls.Count; i++)
                    Them($"xl/worksheets/sheet{i + 1}.xml", sheetXmls[i]);
                foreach (var (path, xml) in extraParts)
                    Them(path, xml);
                foreach (var kv in sheetRels)
                    Them($"xl/worksheets/_rels/sheet{kv.Key + 1}.xml.rels", kv.Value);
            }
            return ms.ToArray();
        }

        private static string ColLetter(int i)
        {
            var s = "";
            i++;
            while (i > 0)
            {
                var m = (i - 1) % 26;
                s = (char)('A' + m) + s;
                i = (i - 1) / 26;
            }
            return s;
        }

        /// <summary>Neo biểu đồ vào vùng ô (twoCellAnchor) và trỏ tới chart part.</summary>
        private static string NeoBieuDoXml(OChart ch, int relId, OSheet sheet)
        {
            // Kích thước thật (EMU) tính từ bề rộng cột và chiều cao dòng của sheet,
            // để trình xem không neo biểu đồ về 0×0 khi đọc thẻ xfrm.
            static int EmuTuCot(double rong) => (int)Math.Round((7 * rong + 5) * 9525);
            const int ChieuCaoDong = 20; // px, khớp defaultRowHeight = 15pt của sheet
            long cx = 0;
            for (int c = ch.FromCol; c <= ch.ToCol && c < sheet.Widths.Count; c++)
                cx += EmuTuCot(sheet.Widths[c]);
            if (cx <= 0) cx = EmuTuCot(14) * Math.Max(1, ch.ToCol - ch.FromCol + 1);
            long cy = (long)(ch.ToRow - ch.FromRow + 1) * ChieuCaoDong * 9525;

            var sb = new StringBuilder();
            sb.Append("<xdr:twoCellAnchor editAs=\"oneCell\">");
            sb.Append($"<xdr:from><xdr:col>{ch.FromCol}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{ch.FromRow}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>");
            sb.Append($"<xdr:to><xdr:col>{ch.ToCol}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{ch.ToRow}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>");
            sb.Append("<xdr:graphicFrame macro=\"\">");
            sb.Append($"<xdr:nvGraphicFramePr><xdr:cNvPr id=\"{100 + relId}\" name=\"Chart {relId}\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>");
            sb.Append($"<xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{cx}\" cy=\"{cy}\"/></xdr:xfrm>");
            sb.Append("<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/chart\">");
            sb.Append($"<c:chart xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" r:id=\"rId{relId}\"/>");
            sb.Append("</a:graphicData></a:graphic></xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor>");
            return sb.ToString();
        }

        /// <summary>Sinh chart1.xml cho biểu đồ tròn/đường, tham chiếu ô của sheet + cache dữ liệu.</summary>
        private static string BieuDoXml(OChart ch)
        {
            var sheetRef = "'" + (ch.SheetName ?? "").Replace("'", "''") + "'";
            string Ref(int col, int row) => $"{sheetRef}!${ColLetter(col)}${row + 1}";
            var catRef = $"{sheetRef}!${ColLetter(ch.CatCol)}${ch.FirstRow + 1}:${ColLetter(ch.CatCol)}${ch.LastRow + 1}";
            var valRef = $"{sheetRef}!${ColLetter(ch.ValCol)}${ch.FirstRow + 1}:${ColLetter(ch.ValCol)}${ch.LastRow + 1}";
            var nameRef = ch.FirstRow > 0 ? Ref(ch.ValCol, ch.FirstRow - 1) : Ref(ch.ValCol, ch.FirstRow);
            var fmt = SecurityElement.Escape(ch.NumberFormat);

            var catCache = new StringBuilder($"<c:strCache><c:ptCount val=\"{ch.Categories.Count}\"/>");
            for (int i = 0; i < ch.Categories.Count; i++)
                catCache.Append($"<c:pt idx=\"{i}\"><c:v>{SecurityElement.Escape(ch.Categories[i])}</c:v></c:pt>");
            catCache.Append("</c:strCache>");

            var valCache = new StringBuilder($"<c:numCache><c:formatCode>{fmt}</c:formatCode><c:ptCount val=\"{ch.Values.Count}\"/>");
            for (int i = 0; i < ch.Values.Count; i++)
                valCache.Append($"<c:pt idx=\"{i}\"><c:v>{ch.Values[i].ToString("0.##########", CultureInfo.InvariantCulture)}</c:v></c:pt>");
            valCache.Append("</c:numCache>");

            var ser = new StringBuilder();
            ser.Append("<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>");
            ser.Append($"<c:tx><c:strRef><c:f>{SecurityElement.Escape(nameRef)}</c:f><c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>{SecurityElement.Escape(ch.SeriesName)}</c:v></c:pt></c:strCache></c:strRef></c:tx>");

            // Biểu đồ tròn: ẩn nhãn của các lát cắt chiếm dưới 0,5% (kể cả 0%)
            // để các nhãn "0%" không chồng lên nhau ở cùng một điểm.
            if (ch.Kind == OChartKind.Pie)
            {
                var nhan = new StringBuilder("<c:dLbls>");
                double tongGiaTri = ch.Values.Sum(v => Math.Max(0d, v));
                for (int i = 0; i < ch.Values.Count; i++)
                {
                    double phanTram = tongGiaTri > 0 ? Math.Max(0d, ch.Values[i]) / tongGiaTri * 100d : 0d;
                    if (phanTram < 0.5)
                        nhan.Append($"<c:dLbl><c:idx val=\"{i}\"/><c:delete val=\"1\"/></c:dLbl>");
                }
                nhan.Append("<c:showLegendKey val=\"0\"/><c:showVal val=\"0\"/><c:showCatName val=\"0\"/>");
                nhan.Append("<c:showSerName val=\"0\"/><c:showPercent val=\"1\"/><c:showBubbleSize val=\"0\"/></c:dLbls>");
                ser.Append(nhan);
            }

            if (ch.Kind == OChartKind.Line)
            {
                ser.Append("<c:spPr><a:ln w=\"28575\" cap=\"rnd\"><a:solidFill><a:srgbClr val=\"1F6FEB\"/></a:solidFill><a:round/></a:ln></c:spPr>");
                ser.Append("<c:marker><c:symbol val=\"circle\"/><c:size val=\"6\"/><c:spPr><a:solidFill><a:srgbClr val=\"1F6FEB\"/></a:solidFill><a:ln w=\"9525\"><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill></a:ln></c:spPr></c:marker>");
            }
            ser.Append($"<c:cat><c:strRef><c:f>{SecurityElement.Escape(catRef)}</c:f>{catCache}</c:strRef></c:cat>");
            ser.Append($"<c:val><c:numRef><c:f>{SecurityElement.Escape(valRef)}</c:f>{valCache}</c:numRef></c:val>");
            if (ch.Kind == OChartKind.Line) ser.Append("<c:smooth val=\"0\"/>");
            ser.Append("</c:ser>");

            var plot = new StringBuilder();
            if (ch.Kind == OChartKind.Pie)
            {
                plot.Append("<c:pieChart><c:varyColors val=\"1\"/>");
                plot.Append(ser);
                plot.Append("<c:firstSliceAng val=\"0\"/></c:pieChart>");
            }
            else
            {
                plot.Append("<c:lineChart><c:grouping val=\"standard\"/><c:varyColors val=\"0\"/>");
                plot.Append(ser);
                plot.Append("<c:marker val=\"1\"/><c:axId val=\"111111111\"/><c:axId val=\"222222222\"/></c:lineChart>");
                plot.Append("<c:catAx><c:axId val=\"111111111\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling>");
                plot.Append("<c:delete val=\"0\"/><c:axPos val=\"b\"/><c:numFmt formatCode=\"General\" sourceLinked=\"1\"/>");
                plot.Append("<c:majorTickMark val=\"none\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/>");
                plot.Append("<c:crossAx val=\"222222222\"/><c:crosses val=\"autoZero\"/><c:auto val=\"1\"/><c:lblAlgn val=\"ctr\"/>");
                plot.Append("<c:lblOffset val=\"100\"/><c:noMultiLvlLbl val=\"0\"/></c:catAx>");
                plot.Append("<c:valAx><c:axId val=\"222222222\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling>");
                plot.Append("<c:delete val=\"0\"/><c:axPos val=\"l\"/><c:majorGridlines/>");
                plot.Append($"<c:numFmt formatCode=\"{fmt}\" sourceLinked=\"0\"/>");
                plot.Append("<c:majorTickMark val=\"out\"/><c:minorTickMark val=\"none\"/><c:tickLblPos val=\"nextTo\"/>");
                plot.Append("<c:crossAx val=\"111111111\"/><c:crosses val=\"autoZero\"/><c:crossBetween val=\"between\"/></c:valAx>");
            }

            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\" ");
            sb.Append("xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" ");
            sb.Append("xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">");
            sb.Append("<c:roundedCorners val=\"0\"/><c:chart>");
            sb.Append("<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/><a:p><a:pPr><a:defRPr sz=\"1100\" b=\"1\"/></a:pPr>");
            sb.Append($"<a:r><a:rPr lang=\"vi-VN\" sz=\"1100\" b=\"1\"/><a:t>{SecurityElement.Escape(ch.Title)}</a:t></a:r></a:p></c:rich></c:tx>");
            sb.Append("<c:overlay val=\"0\"/></c:title><c:autoTitleDeleted val=\"0\"/>");
            sb.Append("<c:plotArea><c:layout/>");
            sb.Append(plot);
            sb.Append("<c:spPr><a:noFill/><a:ln><a:noFill/></a:ln></c:spPr></c:plotArea>");
            sb.Append("<c:legend><c:legendPos val=\"r\"/><c:overlay val=\"0\"/></c:legend>");
            sb.Append("<c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/></c:chart></c:chartSpace>");
            return sb.ToString();
        }

        private const string Styles = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<numFmts count=\"4\">" +
            "<numFmt numFmtId=\"164\" formatCode=\"#,##0;-#,##0;&quot;-&quot;\"/>" +
            "<numFmt numFmtId=\"165\" formatCode=\"0.0%\"/>" +
            "<numFmt numFmtId=\"166\" formatCode=\"#,##0\"/>" +
            "<numFmt numFmtId=\"167\" formatCode=\"0\"/>" +
            "</numFmts>" +
            "<fonts count=\"8\">" +
            "<font><sz val=\"10\"/><name val=\"Times New Roman\"/></font>" +
            "<font><b/><sz val=\"10\"/><name val=\"Times New Roman\"/></font>" +
            "<font><b/><sz val=\"14\"/><name val=\"Times New Roman\"/></font>" +
            "<font><i/><sz val=\"9\"/><name val=\"Times New Roman\"/></font>" +
            "<font><b/><sz val=\"9.5\"/><name val=\"Times New Roman\"/></font>" +
            "<font><b/><sz val=\"11\"/><name val=\"Times New Roman\"/></font>" +
            "<font><sz val=\"9\"/><name val=\"Times New Roman\"/></font>" +
            "<font><b/><i/><sz val=\"13\"/><name val=\"Times New Roman\"/></font>" +
            "</fonts>" +
            "<fills count=\"3\"><fill><patternFill patternType=\"none\"/></fill>" +
            "<fill><patternFill patternType=\"gray125\"/></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FFFFFFFF\"/><bgColor indexed=\"64\"/></patternFill></fill></fills>" +
            "<borders count=\"3\">" +
            "<border><left/><right/><top/><bottom/><diagonal/></border>" +
            "<border><left style=\"thin\"><color rgb=\"FF555555\"/></left><right style=\"thin\"><color rgb=\"FF555555\"/></right>" +
            "<top style=\"thin\"><color rgb=\"FF555555\"/></top><bottom style=\"thin\"><color rgb=\"FF555555\"/></bottom><diagonal/></border>" +
            "<border><left style=\"thin\"><color rgb=\"FF555555\"/></left><right style=\"thin\"><color rgb=\"FF555555\"/></right>" +
            "<top style=\"medium\"><color rgb=\"FF000000\"/></top><bottom style=\"double\"><color rgb=\"FF000000\"/></bottom><diagonal/></border>" +
            "</borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"30\">" +
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"4\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\" wrapText=\"1\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"6\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\" wrapText=\"1\"/></xf>" +
            "<xf numFmtId=\"3\" fontId=\"0\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"3\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"6\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\" wrapText=\"1\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"2\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"3\" fontId=\"1\" fillId=\"2\" borderId=\"2\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"2\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment vertical=\"center\" wrapText=\"1\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            "<xf numFmtId=\"0\" fontId=\"4\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            // 16 Money
            "<xf numFmtId=\"164\" fontId=\"0\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            // 17 MoneyBold
            "<xf numFmtId=\"164\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            // 18 MoneyTotal
            "<xf numFmtId=\"164\" fontId=\"1\" fillId=\"2\" borderId=\"2\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            // 19 Percent
            "<xf numFmtId=\"165\" fontId=\"0\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            // 20 PercentBold
            "<xf numFmtId=\"165\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            // 21 PercentTotal
            "<xf numFmtId=\"165\" fontId=\"1\" fillId=\"2\" borderId=\"2\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            // 22 Integer
            "<xf numFmtId=\"166\" fontId=\"0\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            // 23 IntegerBold
            "<xf numFmtId=\"166\" fontId=\"1\" fillId=\"2\" borderId=\"1\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            // 24 IntegerTotal
            "<xf numFmtId=\"166\" fontId=\"1\" fillId=\"2\" borderId=\"2\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            // 25 MetaLeft — ghi chú in nghiêng canh trái, không khung
            "<xf numFmtId=\"0\" fontId=\"3\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"center\"/></xf>" +
            // 26 BoldRight — nhãn đậm canh phải, không khung
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"right\" vertical=\"center\"/></xf>" +
            // 27 TextPlain — chữ thường canh trái (giá trị trong khối thông tin, tên người ký)
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment horizontal=\"left\" vertical=\"center\"/></xf>" +
            // 28 CenterBoldPlain — tiêu đề ô chữ ký: đậm, canh giữa, không khung
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            // 29 KhauHieu — khẩu hiệu canh giữa, đậm nghiêng 13
            "<xf numFmtId=\"0\" fontId=\"7\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment horizontal=\"center\" vertical=\"center\"/></xf>" +
            "</cellXfs>" +
            "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
            "</styleSheet>";
    }
}
