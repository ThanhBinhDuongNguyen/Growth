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

- Cấu hình tài khoản vận hành riêng của Growth và kiểm tra RBAC cùng chủ sở hữu nghiệp vụ. Các ứng dụng vẫn đăng nhập độc lập; không yêu cầu SSO.
- Kết nối producer OMS/Finance/Ads thật, quản lý credentials qua secret store; chạy contract test với producer thực.
- Chưa có quy tắc FX đã được duyệt. Do đó không được gộp các tiền tệ khác nhau thành một tổng.
- Attribution chưa tự suy ra mapping/evidence; mapping thủ công và chưa thay thế kết luận tài chính.
- Offer/Booking/Live scenarios và proposal/review được lưu trong backend theo scope; campaign budget execution và lệnh gửi ra nền tảng quảng cáo không thuộc phần triển khai này. Admin có thể cấu hình ngưỡng mẫu/chi tiêu theo scope; khi chưa cấu hình đủ, proposal không đủ điều kiện scale.
- Report hiện lọc một số thời điểm SQLite trong bộ nhớ sau query để giữ semantics `DateTimeOffset`; cần chuẩn hóa/store date key và index trước khi dùng dataset lớn.
- Chưa kiểm thử tải cạnh tranh thực tế, restart persistence toàn bộ workflow, concurrency import, H12/H13 production hay toàn bộ cutover rollback. Browser responsive và các quyền được kiểm tra theo phạm vi ghi bên dưới.
- Dùng SQLite cục bộ cho prototype; cần chốt vận hành/backup/migration khi triển khai môi trường dùng chung.

## Kiểm chứng local ngày 12/12/2026

- Backend: 9 test pass, gồm export đúng kỳ/scope, import preview/commit/replay, JSON dòng import và cutover qua nhiều tài khoản.
- Frontend: lint và production build pass.
- Browser: lưu mapping campaign, offer và proposal rồi reload; preview/commit import và tải CSV lỗi; Finance Reviewer không sửa offer/mapping; popup/Escape khi giảm chuyển động đều pass.
- Growth + Finance: 138 kiểm tra màn hình/kích thước 360, 390, 768, 1024, 1440px, không tràn document và không có pageerror.
- CSV report/attribution dùng cùng định nghĩa và bộ lọc với màn hình, kèm snapshot/definition/scope/unknownCount; lịch sử import xuất tất cả batch trong scope, có nhãn riêng.
- Đã giữ source/phase/version của cutover khi freeze và đổi tài khoản; maker không tự duyệt. Giới hạn kiểm chứng: chưa có test rollback sau giao dịch mới hay tải lớn/concurrency thực tế.
- Dữ liệu dùng trong browser test được cách ly trong artifacts, không sửa database người dùng. Đây là prototype local, chưa xác nhận connector Ads/OMS/Finance production.

Test nhanh: chạy START-LOCAL.cmd; dùng analyst / GrowthDemo!2026. Tạo mapping tại Đối chiếu attribution, lưu offer/proposal rồi tải lại. Dùng owner để kiểm tra review; dùng admin và owner độc lập khi kiểm tra chuyển nguồn.

## Hoàn thiện cấu hình ngày 12/12/2026

- Màn Nguồn có policy theo legal entity/shop/channel: ngưỡng chi tiêu, cỡ mẫu và cửa sổ attribution. Admin ghi, các vai trò khác đọc; mỗi thay đổi cần lý do, version và audit từ phiên đăng nhập. Các ngưỡng nghiệp vụ không tự điền giả định.
- Proposal đóng băng version policy khi tạo; policy đổi thì không duyệt proposal cũ, cần đánh giá lại. Attribution có cấu hình vẫn là xác nhận thủ công (`CONFIGURED_MANUAL`), không tự tính lại lịch sử.
- Có bảng chỉ rõ transport CSV/API được hỗ trợ; không đồng nghĩa connector production đã kết nối. Không gửi lệnh chạy quảng cáo.
- Kiểm chứng: 11 test backend, lint/build pass; 4 nhóm browser pass (lưu/reload policy, refresh proposal, phân quyền và 5 kích thước). Migration trên bản sao DB giữ nguyên các dòng nghiệp vụ và không có lỗi khóa ngoại.

## Gán attribution có chứng cứ — đợt tiếp theo 12/12/2026

- Tại Đối chiếu attribution → Xem bằng chứng, Analyst/Admin có thể chọn event nguồn và trọng số rồi xác nhận thủ công. Nguồn lấy từ API trong scope; không thêm event giả vào DB người dùng. Admin cần cấu hình policy trước.
- `GET /api/growth/attribution/evidence?orderId=...` trả event cùng tiền tệ, có campaign mapping duy nhất và đúng nền tảng. Event ID trùng giữa các measurement source hoặc campaign ID mơ hồ bị loại; API ghi cũng kiểm tra lại các điều kiện này. Chưa suy được quan hệ click/order hay cửa sổ từ touchpoint đáng tin cậy nên người xác nhận phải kiểm tra, không coi đây là attribution tự động.
- `POST /api/growth/attribution/assign` giữ audit/evidence/version và trọng số không vượt 100%; key cũ replay kết quả, gán lại cùng campaign/model bằng key mới trả `ALREADY_ATTRIBUTED`. Popup không ghi đè lịch sử; lỗi policy có nút tải lại.
- Conversion ingest chuẩn hóa mã tiền tệ và đưa tiền tệ vào kiểm tra event trùng. Key của request duplicate cũng được giữ để không thể tái dùng với payload khác.
- Regression: 13 test backend pass; frontend lint/production build pass. Browser 5 nhóm kiểm tra pass, có stale policy, mất response rồi retry cùng key, reload, quyền Finance Reviewer và 5 kích thước. Một assignment và một audit được ghi cho fixture dù retry; khóa ngoại không lỗi.
- Không thêm migration, dependency hoặc credentials. DB thật không đổi; mọi fixture/ảnh/log của đợt này ở `artifacts/growth-attribution-20261212` trong workspace.
