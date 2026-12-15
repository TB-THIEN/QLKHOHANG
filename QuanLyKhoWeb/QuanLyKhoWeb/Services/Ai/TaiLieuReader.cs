using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using UglyToad.PdfPig;

namespace QuanLyKhoWeb.Services.Ai
{
    public class KetQuaDocTaiLieu
    {
        public bool ThanhCong { get; init; }
        public string? Loi { get; init; }
        public string TenTep { get; init; } = string.Empty;
        public string NoiDung { get; init; } = string.Empty;
        public bool BiCat { get; init; }
    }

    // Đọc nội dung văn bản từ tệp người dùng tải lên để đưa vào ngữ cảnh trợ lý.
    // Giới hạn số ký tự để không đốt token và không làm chậm khung chat.
    public class TaiLieuReader
    {
        public const long KichThuocToiDa = 15L * 1024 * 1024;
        public const int SoKyTuToiDa = 30000;

        private static readonly string[] DuoiHoTro =
            { ".txt", ".csv", ".md", ".docx", ".doc", ".xlsx", ".xls", ".pdf" };

        private readonly ILogger<TaiLieuReader> _logger;

        public TaiLieuReader(ILogger<TaiLieuReader> logger) => _logger = logger;

        public async Task<KetQuaDocTaiLieu> DocAsync(IFormFile file, CancellationToken ct = default)
        {
            if (file == null || file.Length == 0)
                return Loi("", "Tệp rỗng hoặc không đọc được.");

            var ten = Path.GetFileName(file.FileName);
            var duoi = Path.GetExtension(ten).ToLowerInvariant();
            if (!DuoiHoTro.Contains(duoi))
                return Loi(ten, "Chỉ hỗ trợ .txt, .csv, .doc/.docx, .xls/.xlsx và .pdf.");
            if (file.Length > KichThuocToiDa)
                return Loi(ten, "Tệp quá lớn. Vui lòng chọn tệp dưới 15 MB.");

            try
            {
                string noiDung;
                await using var stream = file.OpenReadStream();

                switch (duoi)
                {
                    case ".txt":
                    case ".csv":
                    case ".md":
                        noiDung = await DocVanBanAsync(stream, ct);
                        break;
                    case ".docx":
                        noiDung = DocDocx(stream);
                        break;
                    case ".xlsx":
                        noiDung = DocXlsx(stream);
                        break;
                    case ".pdf":
                        noiDung = DocPdf(stream);
                        break;
                    case ".doc":
                        if (!OperatingSystem.IsWindows())
                            return Loi(ten, "Tệp .doc cũ chỉ đọc được trên máy chủ Windows có Microsoft Word. " +
                                "Vui lòng lưu lại thành .docx rồi tải lên.");
                        noiDung = await DocWordCuAsync(stream, duoi, ct);
                        break;
                    case ".xls":
                        if (!OperatingSystem.IsWindows())
                            return Loi(ten, "Tệp .xls cũ chỉ đọc được trên máy chủ Windows có Microsoft Excel. " +
                                "Vui lòng lưu lại thành .xlsx rồi tải lên.");
                        noiDung = await DocExcelCuAsync(stream, duoi, ct);
                        break;
                    default:
                        return Loi(ten, "Định dạng tệp chưa được hỗ trợ.");
                }

                noiDung = ChuanHoa(noiDung);
                if (string.IsNullOrWhiteSpace(noiDung))
                    return Loi(ten, "Không tìm thấy nội dung văn bản trong tệp. " +
                        "Nếu là bản scan/ảnh, vui lòng dùng tệp có lớp văn bản.");

                var biCat = noiDung.Length > SoKyTuToiDa;
                if (biCat) noiDung = noiDung[..SoKyTuToiDa];

                return new KetQuaDocTaiLieu
                {
                    ThanhCong = true,
                    TenTep = ten,
                    NoiDung = noiDung,
                    BiCat = biCat
                };
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Không đọc được tệp {TenTep}", ten);
                return Loi(ten, "Không đọc được nội dung tệp này. " +
                    "Vui lòng thử lưu lại dưới định dạng .docx/.xlsx/.pdf rồi tải lên.");
            }
        }

        private static KetQuaDocTaiLieu Loi(string ten, string loi)
            => new() { ThanhCong = false, TenTep = ten, Loi = loi };

        private static async Task<string> DocVanBanAsync(Stream stream, CancellationToken ct)
        {
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();

            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

            try
            {
                return new UTF8Encoding(false, true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                // Tệp CSV cũ thường dùng bảng mã 8-bit; Latin1 đọc được mà không ném lỗi.
                return Encoding.Latin1.GetString(bytes);
            }
        }

        private static string DocDocx(Stream stream)
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            KiemTraGiaiNen(zip);
            var entry = zip.GetEntry("word/document.xml")
                ?? throw new InvalidDataException("Tệp .docx thiếu document.xml.");
            using var xml = entry.Open();
            var doc = XDocument.Load(xml);
            XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

            var dong = new List<string>();
            foreach (var p in doc.Descendants(w + "p"))
            {
                var sb = new StringBuilder();
                foreach (var node in p.Descendants())
                {
                    if (node.Name == w + "t") sb.Append(node.Value);
                    else if (node.Name == w + "tab") sb.Append('\t');
                    else if (node.Name == w + "br") sb.Append('\n');
                }
                var text = sb.ToString().TrimEnd();
                if (!string.IsNullOrWhiteSpace(text)) dong.Add(text);
            }
            return string.Join("\n", dong);
        }

        private static void KiemTraGiaiNen(ZipArchive zip)
        {
            if (zip.Entries.Count > 4096 || zip.Entries.Sum(e => e.Length) > 64L * 1024 * 1024)
                throw new InvalidDataException("Tài liệu sau khi giải nén quá lớn.");
        }

        private static string DocXlsx(Stream stream)
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            KiemTraGiaiNen(zip);
            XNamespace ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

            var shared = new List<string>();
            var entryShared = zip.GetEntry("xl/sharedStrings.xml");
            if (entryShared != null)
            {
                using var s = entryShared.Open();
                var doc = XDocument.Load(s);
                foreach (var si in doc.Descendants(ns + "si"))
                    shared.Add(string.Concat(si.Descendants(ns + "t").Select(t => t.Value)));
            }

            // Tên sheet (nếu đọc được) để người dùng dễ đối chiếu.
            var tenSheet = new Dictionary<int, string>();
            var entryWb = zip.GetEntry("xl/workbook.xml");
            if (entryWb != null)
            {
                using var s = entryWb.Open();
                var doc = XDocument.Load(s);
                var i = 1;
                foreach (var sh in doc.Descendants(ns + "sheet"))
                    tenSheet[i++] = sh.Attribute("name")?.Value ?? $"Sheet {i - 1}";
            }

            var ketQua = new StringBuilder();
            var sheets = zip.Entries
                .Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase)
                    && e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var soSheet = 0;
            foreach (var entry in sheets)
            {
                soSheet++;
                if (soSheet > 20) break;
                if (ketQua.Length > 0) ketQua.AppendLine();
                ketQua.AppendLine($"[{tenSheet.GetValueOrDefault(soSheet, $"Sheet {soSheet}")}]");

                using var s = entry.Open();
                var doc = XDocument.Load(s);
                var soDong = 0;
                foreach (var row in doc.Descendants(ns + "row"))
                {
                    if (++soDong > 5000) { ketQua.AppendLine("...(đã lược bớt)"); break; }
                    var o = new List<string>();
                    foreach (var c in row.Elements(ns + "c"))
                    {
                        var kieu = c.Attribute("t")?.Value;
                        string giaTri;
                        if (kieu == "inlineStr")
                            giaTri = string.Concat(c.Descendants(ns + "t").Select(t => t.Value));
                        else
                        {
                            var v = c.Element(ns + "v")?.Value ?? "";
                            if (kieu == "s" && int.TryParse(v, out var idx)
                                && idx >= 0 && idx < shared.Count)
                                giaTri = shared[idx];
                            else
                                giaTri = v;
                        }
                        o.Add(giaTri.Trim());
                    }
                    if (o.Any(x => !string.IsNullOrWhiteSpace(x)))
                        ketQua.AppendLine(string.Join(" | ", o));
                    if (ketQua.Length > SoKyTuToiDa * 2) return ketQua.ToString();
                }
            }

            return ketQua.ToString();
        }

        private static string DocPdf(Stream stream)
        {
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            ms.Position = 0;
            using var pdf = PdfDocument.Open(ms);
            var sb = new StringBuilder();
            foreach (var page in pdf.GetPages())
            {
                sb.AppendLine(page.Text);
                if (sb.Length > SoKyTuToiDa * 2) break;
            }
            return sb.ToString();
        }

        // .doc/.xls là định dạng nhị phân cũ. Trên Windows có Office thì dùng COM để đọc;
        // nếu máy chủ không có Office, trả lỗi hướng dẫn lưu sang định dạng mới.
        private async Task<string> DocWordCuAsync(Stream stream, string duoi, CancellationToken ct)
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException(".doc chỉ đọc được trên Windows.");

            var tep = await LuuTepTamAsync(stream, duoi, ct);
            dynamic? word = null;
            dynamic? doc = null;
            try
            {
                var kieu = Type.GetTypeFromProgID("Word.Application");
                if (kieu == null)
                    throw new InvalidOperationException("Máy chủ không cài Microsoft Word.");

                word = Activator.CreateInstance(kieu)!;
                word.Visible = false;
                word.AutomationSecurity = 3; // msoAutomationSecurityForceDisable
                word.Options.UpdateLinksAtOpen = false;
                word.DisplayAlerts = 0;
                doc = word.Documents.Open(tep, ReadOnly: true, AddToRecentFiles: false, Visible: false);
                string text = doc.Content.Text ?? "";
                return text;
            }
            finally
            {
                try { doc?.Close(false); } catch { }
                try { word?.Quit(false); } catch { }
                try { File.Delete(tep); } catch { }
            }
        }

        private async Task<string> DocExcelCuAsync(Stream stream, string duoi, CancellationToken ct)
        {
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException(".xls chỉ đọc được trên Windows.");

            var tep = await LuuTepTamAsync(stream, duoi, ct);
            dynamic? excel = null;
            dynamic? wb = null;
            try
            {
                var kieu = Type.GetTypeFromProgID("Excel.Application");
                if (kieu == null)
                    throw new InvalidOperationException("Máy chủ không cài Microsoft Excel.");

                excel = Activator.CreateInstance(kieu)!;
                excel.Visible = false;
                excel.AutomationSecurity = 3;
                excel.EnableEvents = false;
                excel.DisplayAlerts = false;
                wb = excel.Workbooks.Open(tep, UpdateLinks: 0, ReadOnly: true, AddToMru: false);
                var sb = new StringBuilder();

                var soSheet = Math.Min(20, (int)wb.Worksheets.Count);
                for (var i = 1; i <= soSheet; i++)
                {
                    dynamic sh = wb.Worksheets[i];
                    sb.AppendLine($"[{sh.Name}]");
                    dynamic vung = sh.UsedRange;
                    var soDong = Math.Min(5000, (int)vung.Rows.Count);
                    var soCot = Math.Min(200, (int)vung.Columns.Count);
                    object[,]? duLieu = null;
                    try { duLieu = (object[,])vung.Value2; } catch { }

                    for (var r = 1; r <= soDong; r++)
                    {
                        var o = new List<string>();
                        for (var c = 1; c <= soCot; c++)
                        {
                            var val = duLieu?[r, c];
                            o.Add(val?.ToString()?.Trim() ?? "");
                        }
                        if (o.Any(x => !string.IsNullOrWhiteSpace(x)))
                            sb.AppendLine(string.Join(" | ", o));
                    }
                    if (sb.Length > SoKyTuToiDa * 2) break;
                }
                return sb.ToString();
            }
            finally
            {
                try { wb?.Close(false); } catch { }
                try { excel?.Quit(); } catch { }
                try { File.Delete(tep); } catch { }
            }
        }

        private static async Task<string> LuuTepTamAsync(Stream stream, string duoi, CancellationToken ct)
        {
            var tep = Path.Combine(Path.GetTempPath(), "tro-ly-" + Guid.NewGuid().ToString("N") + duoi);
            await using var fs = File.Create(tep);
            await stream.CopyToAsync(fs, ct);
            return tep;
        }

        private static string ChuanHoa(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            // Gộp nhiều dòng trống liên tiếp để tiết kiệm token.
            var dong = text.Split('\n')
                .Select(x => x.TrimEnd())
                .Where((x, i) => !string.IsNullOrWhiteSpace(x) || (i > 0 && i < text.Length - 1));
            return string.Join("\n", dong).Trim();
        }
    }
}
