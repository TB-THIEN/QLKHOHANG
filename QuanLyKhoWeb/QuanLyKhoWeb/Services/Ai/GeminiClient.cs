using Microsoft.Extensions.Options;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace QuanLyKhoWeb.Services.Ai
{
    // Một lượt gọi model trả về: có thể là câu trả lời bằng chữ, hoặc lời gọi công cụ,
    // hoặc cả hai. Parts giữ nguyên JSON gốc (kể cả thoughtSignature) để gửi lại ở vòng sau.
    public class KetQuaGoiModel
    {
        public bool ThanhCong { get; init; }
        public string? Loi { get; init; }
        public string? VanBan { get; init; }
        public List<LoiGoiCongCu> GoiCongCu { get; init; } = new();

        // Nội dung "model" nguyên bản (giữ thoughtSignature) để nối vào lịch sử hội thoại.
        public JsonArray? PartsGoc { get; init; }
    }

    public class LoiGoiCongCu
    {
        public string Ten { get; init; } = string.Empty;
        public JsonObject ThamSo { get; init; } = new();
        public string? Id { get; init; }
    }

    // Gọi Gemini qua API gốc (v1beta/models/{model}:generateContent).
    // Không dùng endpoint "OpenAI-compatible" vì loại khóa API hiện tại trả 404 ở đó.
    public class GeminiClient
    {
        private readonly HttpClient _http;
        private readonly AiCauHinh _cauHinh;
        private readonly ILogger<GeminiClient> _nhatKy;

        public GeminiClient(HttpClient http, IOptions<AiCauHinh> cauHinh, ILogger<GeminiClient> nhatKy)
        {
            _http = http;
            _cauHinh = cauHinh.Value;
            _nhatKy = nhatKy;
        }

        public async Task<KetQuaGoiModel> GoiAsync(
            string chiDanHeThong,
            JsonArray lichSu,
            JsonArray? khaiBaoCongCu,
            CancellationToken ct = default)
        {
            var thanRequest = new JsonObject
            {
                ["systemInstruction"] = new JsonObject
                {
                    ["parts"] = new JsonArray(new JsonObject { ["text"] = chiDanHeThong })
                },
                // Clone: JsonNode không cho gán cùng một node vào hai cha, mà vòng lặp
                // gọi lại GoiAsync nhiều lần với cùng mảng lichSu.
                ["contents"] = lichSu.DeepClone(),
                ["generationConfig"] = new JsonObject
                {
                    ["maxOutputTokens"] = _cauHinh.MaxTokens,
                    ["temperature"] = 0.2
                }
            };
            if (khaiBaoCongCu != null && khaiBaoCongCu.Count > 0)
            {
                thanRequest["tools"] = new JsonArray(new JsonObject
                {
                    ["functionDeclarations"] = khaiBaoCongCu.DeepClone()
                });
            }

            var url = $"{_cauHinh.BaseUrl.TrimEnd('/')}/models/{Uri.EscapeDataString(_cauHinh.Model)}:generateContent";

            // Gemini đôi khi trả 503 khi model đang quá tải -> thử lại 2 lần là đủ cho một thao tác UI.
            for (var lanThu = 1; lanThu <= 2; lanThu++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(thanRequest.ToJsonString(), Encoding.UTF8, "application/json")
                };
                request.Headers.TryAddWithoutValidation("x-goog-api-key", _cauHinh.ApiKey);

                try
                {
                    using var response = await _http.SendAsync(request, ct);
                    var noiDung = await response.Content.ReadAsStringAsync(ct);

                    if (response.StatusCode == HttpStatusCode.ServiceUnavailable && lanThu < 2)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(2), ct);
                        continue;
                    }

                    if (!response.IsSuccessStatusCode)
                        return new KetQuaGoiModel { ThanhCong = false, Loi = DocLoi(noiDung, response.StatusCode) };

                    return PhanTich(noiDung);
                }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested)
                {
                    return new KetQuaGoiModel { ThanhCong = false, Loi = "Máy chủ AI phản hồi quá lâu. Vui lòng thử lại." };
                }
                catch (HttpRequestException ex)
                {
                    // Chi tiết kỹ thuật chỉ ghi log, không hiện câu tiếng Anh ra giao diện.
                    _nhatKy.LogWarning(ex, "Không kết nối được tới dịch vụ AI.");
                    return new KetQuaGoiModel { ThanhCong = false, Loi = "Không kết nối được tới dịch vụ AI. Kiểm tra kết nối mạng rồi thử lại." };
                }
            }

            return new KetQuaGoiModel { ThanhCong = false, Loi = "Dịch vụ AI đang quá tải. Vui lòng thử lại sau ít phút." };
        }

        private static KetQuaGoiModel PhanTich(string json)
        {
            JsonNode? goc;
            try { goc = JsonNode.Parse(json); }
            catch (JsonException) { return new KetQuaGoiModel { ThanhCong = false, Loi = "Phản hồi AI không đọc được." }; }

            var ungVien = goc?["candidates"]?.AsArray().FirstOrDefault();
            var parts = ungVien?["content"]?["parts"]?.AsArray();
            if (parts == null || parts.Count == 0)
            {
                var lyDo = ungVien?["finishReason"]?.GetValue<string>();
                var thongBao = lyDo switch
                {
                    "SAFETY" => "Nội dung bị bộ lọc an toàn của AI từ chối.",
                    "MAX_TOKENS" => "Câu trả lời quá dài nên bị cắt. Vui lòng hỏi ngắn gọn hơn.",
                    _ => "AI không trả về nội dung nào. Vui lòng thử lại."
                };
                return new KetQuaGoiModel { ThanhCong = false, Loi = thongBao };
            }

            var vanBan = new StringBuilder();
            var danhSachGoi = new List<LoiGoiCongCu>();

            foreach (var part in parts)
            {
                var chu = part?["text"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(chu)) vanBan.Append(chu);

                var goi = part?["functionCall"];
                if (goi != null)
                {
                    danhSachGoi.Add(new LoiGoiCongCu
                    {
                        Ten = goi["name"]?.GetValue<string>() ?? string.Empty,
                        ThamSo = goi["args"] as JsonObject ?? new JsonObject(),
                        Id = goi["id"]?.GetValue<string>()
                    });
                }
            }

            return new KetQuaGoiModel
            {
                ThanhCong = true,
                VanBan = vanBan.Length > 0 ? vanBan.ToString() : null,
                GoiCongCu = danhSachGoi,
                PartsGoc = parts.DeepClone().AsArray()
            };
        }

        private string DocLoi(string json, HttpStatusCode status)
        {
            string? thongBao = null;
            string? maLoi = null;
            string? lyDo = null;
            try
            {
                var loi = JsonNode.Parse(json)?["error"];
                thongBao = loi?["message"]?.GetValue<string>();
                maLoi = loi?["status"]?.GetValue<string>();
                if (loi?["details"] is JsonArray chiTiet)
                {
                    foreach (var ct in chiTiet)
                    {
                        var r = ct?["reason"]?.GetValue<string>();
                        if (!string.IsNullOrWhiteSpace(r)) { lyDo = r; break; }
                    }
                }
            }
            catch (JsonException) { /* nội dung lỗi không phải JSON */ }

            // Thông báo gốc của Google là tiếng Anh: chỉ ghi log để tra cứu,
            // còn người dùng luôn nhận câu tiếng Việt bên dưới.
            _nhatKy.LogWarning("Dịch vụ AI trả lỗi {Status} ({MaLoi}/{LyDo}): {ThongBao}",
                (int)status, maLoi, lyDo, thongBao);

            if (maLoi == "RESOURCE_EXHAUSTED" || (int)status == 429)
                return "Đã hết hạn mức gọi AI. Vui lòng thử lại sau.";
            if (maLoi == "UNAVAILABLE" || lyDo == "OVERLOADED" || (int)status == 503)
                return "Dịch vụ AI đang quá tải. Vui lòng thử lại sau ít phút.";
            if (lyDo is "API_KEY_INVALID" or "API_KEY_EXPIRED" or "API_KEY_SERVICE_BLOCKED"
                || maLoi is "UNAUTHENTICATED" or "PERMISSION_DENIED"
                || (int)status is 401 or 403)
                return "Khóa API của trợ lý AI không hợp lệ hoặc đã bị thu hồi. "
                    + "Quản trị viên cần cập nhật lại khóa rồi khởi động lại ứng dụng.";
            if (maLoi == "NOT_FOUND" || (int)status == 404)
                return "Không tìm thấy mô hình AI đang cấu hình. Quản trị viên kiểm tra lại tên mô hình.";
            if ((int)status == 400)
                return "Yêu cầu gửi tới dịch vụ AI không hợp lệ. Vui lòng thử lại với câu hỏi ngắn gọn hơn.";
            if ((int)status >= 500)
                return "Dịch vụ AI đang gặp sự cố. Vui lòng thử lại sau ít phút.";

            // Không lộ chi tiết kỹ thuật ra UI, chỉ ghi mã trạng thái để dễ tra log.
            return "Không gọi được dịch vụ AI. Vui lòng thử lại sau.";
        }
    }
}
