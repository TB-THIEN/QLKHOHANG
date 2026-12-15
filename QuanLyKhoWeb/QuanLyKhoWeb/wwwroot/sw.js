// Chỉ thay trang lỗi kết nối khi mở trang. Không lưu phiên, số liệu kho hay gửi lại biểu mẫu.
self.addEventListener('fetch', event => {
    const request = event.request;
    if (request.method !== 'GET' || request.mode !== 'navigate' ||
        new URL(request.url).origin !== self.location.origin) return;

    event.respondWith(fetch(request).catch(() => new Response(`<!doctype html>
        <html lang="vi">
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Không thể kết nối kho</title>
        <body style="margin:12vh auto;padding:24px;max-width:28rem;font:16px/1.5 system-ui;color:#10202e;background:#f2f7fc">
            <h1 style="font-size:22px">Không thể kết nối kho</h1>
            <p>Kiểm tra kết nối mạng rồi thử lại để xem dữ liệu mới nhất.</p>
            <a href="" style="color:#1462aa">Thử lại</a>
        </body></html>`, {
        status: 503,
        headers: { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' }
    })));
});
