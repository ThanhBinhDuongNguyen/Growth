# Growth backend handoff

## Trạng thái

Prototype backend và frontend API mode đã được nối cho report, import, exceptions, source cutover, attribution và inbound contracts. Đây chưa phải kết nối production với hệ thống nguồn. Dữ liệu seed là giả lập và được gắn `DEMO`.

| Requirement | Endpoint/service | Kiểm chứng hiện có | Trạng thái |
|---|---|---|---|
| GRO-F01–F06: báo cáo, attribution và scope | `GET /api/growth/meta`, `/report`, `/attribution`; `GrowthReportingService` | API integration tests kiểm tra session, shop scope, spend period aggregate và report | Implemented; báo cáo hiện vẫn có giới hạn chỉ số/coverage xem bên dưới |
| GRO-IM: import preview/commit | `POST /api/growth/imports/preview`, `POST /{batchId}/commit`, `GET /{batchId}/rows` | Integration test xác nhận preview không ghi vào report, commit, replay cùng key và revision cũ/mới | Implemented; concurrency/atomic batch dưới đây chưa có kiểm chứng |
| GRO-EX: exception workflow | `GET /api/growth/exceptions`, `POST /exceptions/{caseId}/transition` | Có test transition/version/role trong `tests/Growth.Tests/GrowthApiTests.cs`; **test mới thêm chưa chạy ở lượt hoàn tất này** | Implemented; chưa nối hệ thống ticket ngoài |
| GRO-SW: source cutover | `/api/growth/sources/{source}/cutover/{precheck,freeze,reconcile,approve,activate}` | Unique partial index bảo vệ một writer trên scope; chưa có test đủ các bước cutover và rollback | Implemented prototype; chưa xác nhận production |
| GRO-SA: authentication/authorization | `/api/auth/{csrf,demo-login,session,logout}` và `CurrentActor` | Integration tests kiểm tra unauthenticated, role và scope cơ bản | Dev identity giả lập; cần SSO/identity provider thật trước production |
| H07: order outcome | `POST /internal/contracts/H07/events` | Integration principal + replay test, không tạo projection lặp | Contract test stand-in; chưa có kết nối OMS thật |
| H12: refund outcome | `POST /internal/contracts/H12/events` | Endpoint và versioned projection có trong code; không có test H12 hiện tại | Implemented, chưa đủ test |
| H13: settlement outcome | `POST /internal/contracts/H13/events` | Endpoint và versioned projection có trong code; không có test H13 hiện tại | Implemented, chưa đủ test |
| UI API mode / không fallback | `growthService.js`, Dashboard, Growth workspace | `npm run lint` và `npm run build` thành công trong lần kiểm chứng hiện tại | Implemented; cần kiểm tra tương tác trình duyệt và reload sau khi chạy local |

## Lệnh chạy và kết quả ghi nhận

Xem hướng dẫn chạy ở [README.md](../README.md). Lần kiểm chứng hiện tại: `dotnet build Growth.sln --no-restore` thành công, 0 warning/0 error; `npm run lint` và `npm run build` thành công. Ở lần trước khi tạm dừng, `dotnet test Growth.sln` có 3 test pass; sau đó đã bổ sung exception workflow test nhưng chưa chạy lại test suite.

Schema checker Python và Postman CLI chưa chạy được do shim thực thi Windows không khởi động trong môi trường trước đó. Không có kết quả được tuyên bố cho hai công cụ này. Tài liệu contract/schema và Postman collection là mẫu để chạy thủ công.

## API và quyền

| Route group | Tác vụ | Quyền chính |
|---|---|---|
| `/api/growth/report`, `/attribution`, `/meta` | Đọc report, mapping và attribution theo legal entity/shop/channel | Session hợp lệ và scope được cấp |
| `/api/growth/imports/*` | Preview, commit, đọc lỗi batch | Growth Analyst hoặc Admin; commit cần checksum và Idempotency-Key |
| `/api/growth/exceptions/*` | Đọc và chuyển trạng thái case | Analyst xử lý; Admin/Finance Reviewer thực hiện quyết định cần phê duyệt |
| `/api/growth/sources/*/cutover/*` | Precheck, freeze, reconcile, approve, activate | Theo role của từng action và scope |
| `/internal/contracts/H07|H12|H13/events` | Nhận event contract | Integration principal; source và scope được kiểm tra server-side |
| `/api/growth/exports/{dataset}` | CSV export | Session + scope; dữ liệu serialize từ backend |

Ghi thay đổi API dùng CSRF header `X-CSRF-TOKEN`; authentication prototype hiện dùng cookie session. Demo login chỉ được bật trong Development.

## Giới hạn và việc còn lại trước production

- Thay demo login bằng identity provider thật; kiểm tra RBAC cùng chủ sở hữu nghiệp vụ.
- Kết nối producer OMS/Finance/Ads thật, quản lý credentials qua secret store; chạy contract test với producer thực.
- Chưa có quy tắc FX đã được duyệt. Do đó không được gộp các tiền tệ khác nhau thành một tổng.
- Attribution chưa tự suy ra mapping/evidence; mapping thủ công và chưa thay thế kết luận tài chính.
- Offer/Booking/Live scenarios và proposal/review được lưu trong backend theo scope; campaign budget execution và lệnh gửi ra nền tảng quảng cáo không thuộc phần triển khai này. Policy ngưỡng mẫu/chi tiêu còn chưa cấu hình nên proposal hiện không đủ điều kiện scale.
- Report hiện lọc một số thời điểm SQLite trong bộ nhớ sau query để giữ semantics `DateTimeOffset`; cần chuẩn hóa/store date key và index trước khi dùng dataset lớn.
- Chưa kiểm thử cạnh tranh thật giữa DbContext, restart persistence, mobile/browser interaction, concurrency import, H12/H13, hay toàn bộ cutover rollback.
- Dùng SQLite cục bộ cho prototype; cần chốt vận hành/backup/migration khi triển khai môi trường dùng chung.
