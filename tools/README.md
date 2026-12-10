# tools

## `link_sql_edges.py`

Graphify không tạo node cho string literal và chủ động bỏ edge `calls`/`references`
giữa `.cs` và `.sql`, nên graph mặc định **không có edge nào** từ C# sang stored
procedure. Script này bổ sung edge `executes` từ method C# đang gọi Dapper sang
node `sp_*` trong `graphify-out/graph.json`.

- Đọc 23 call-site `ExecuteAsync/QueryAsync("sp_...")` trong code.
- Nối tới 18 node SP trong `database/Do_An_Kho.sql`.
- Idempotent: chạy lại chỉ báo "đã có", không nhân đôi edge.

Quy trình sau mỗi lần build lại graph:

```powershell
graphify .
python tools/link_sql_edges.py
graphify cluster-only . --no-label
graphify export html --graph graphify-out/graph.json
```

Kiểm tra nhanh:

```powershell
graphify path "DonHangService.TaoDonHangAsync" "sp_TaoDonHang"
# DonHangService.TaoDonHangAsync() --executes [EXTRACTED]--> sp_TaoDonHang()
```
