# NexusOMS · Marketing & Growth

Frontend prototype cho các màn hình GRO-01 đến GRO-08. Dữ liệu hiện lấy qua `growthService` từ `public/mockDatabase.json`; fixture được dựng từ các sample nội bộ và luôn được gắn nhãn DEMO.

## Chạy ứng dụng

```powershell
npm install
npm run dev
```

Kiểm tra trước khi bàn giao:

```powershell
npm run lint
npm run build
```

## Cấu trúc

- `src/pages/growth/` — màn hình báo cáo, attribution, offer margin, proposals, imports, exceptions, sources và export.
- `src/components/growth/` — panel, bảng, trạng thái và notice dùng chung.
- `src/components/layout/` — sidebar và bộ lọc phạm vi/vai trò.
- `src/features/dashboard/` — Redux state cho điều hướng, kỳ, shop, kênh và vai trò demo.
- `src/services/` — lớp fetch dữ liệu để thay fixture bằng API backend.
- `src/utils/` — đọc CSV, xuất CSV, định dạng tiền/số.
- `public/mockDatabase.json` — fixture v2, số tiền VND nguyên, có trạng thái coverage và source evidence.

## Phạm vi prototype

Thao tác nhập batch, proposal, exception và scenario được giữ trong `localStorage`; chúng chưa ghi xuống database/backend. Chỉ có dữ liệu mẫu Demo shop · TikTok · 01–16/11/2026. Fixture cố ý giữ campaign attribution, COGS, refund và bank reconciliation ở trạng thái chưa đủ dữ liệu. CSV nhập vào cần map sang schema nội bộ trước khi commit.
