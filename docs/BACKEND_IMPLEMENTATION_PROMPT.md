# Thay fixture và localStorage Growth bằng backend .NET

Repo đích: E:\7 Project\prototypes\05-growth\Growth

## Cách làm việc bắt buộc

Bạn là kỹ sư backend thực hiện module được chỉ định trong repo hiện có của Bình. Giao tiếp bằng tiếng Việt. Trước khi viết hoặc sửa code, đọc AGENTS.md, khảo sát git status và nguồn liên quan, trình bày plan theo thứ tự, lý do, file sẽ đổi và trade-off, rồi CHỜ Bình xác nhận. Prompt này không thay thế bước duyệt plan. Sau khi được duyệt, thực hiện và kiểm tra đầy đủ phạm vi đã chốt; không dừng ở scaffold/CRUD mẫu.

Giữ nguyên mọi thay đổi có sẵn. Không reset/clean database, xóa migration, git add -A, commit, push, tạo remote hoặc sửa sibling repo. Chỉ đề xuất tách thêm repo/package nếu Bình yêu cầu. Nếu nguồn tham chiếu không truy cập được, ghi rõ phần thiếu trong plan, không tự bịa đã đọc.

## Nguồn và mẫu phải đọc

- Finance tham khảo: E:\7 Project\prototypes\06-finance\Finanace. Đọc backend/Finance.Api/Program.cs, backend/Finance.Api/Security/CurrentActor.cs, backend/Finance.Application/Imports/ImportBatchService.cs, backend/Finance.Infrastructure/Persistence/FinanceDbContext.cs, tests/Finance.Tests/FinanceApiTests.cs và docs/IMPLEMENTATION_STATUS.md.
- WMS tham khảo: E:\7 Project\prototypes\04-wms-rma\WMS - Warehouse Management System. Đọc backend/NexusOms.WmsRma.Api/Program.cs, backend/NexusOms.WmsRma.Api/Data/WmsDbContext.cs, backend/NexusOms.WmsRma.Api/Services/WmsService.cs, backend/NexusOms.WmsRma.Api/Controllers/WmsController.cs và tests/NexusOms.WmsRma.Tests/ReplenishmentFlowTests.cs.
- Yêu cầu chung: E:\7 Project\docs\NexusOMS_6_Phan_He_Build (4)\00_Pham_Vi_Build_Theo_Kenh.md; 00_Hop_dong_chung.xlsx các sheet State Map, Quy uoc payload, RBAC shop, Semantic contract, UAT r2; contracts/README.md; samples/README.md; samples/data_dictionary.csv.
- Đọc workbook riêng của module nêu bên dưới: MoSCoW build, BR, Handoff, UAT r2, Quyen so huu. Lập bảng requirement ID → endpoint/service → test → trạng thái thực tế. JSON Schema là nguồn cấu trúc envelope; workbook là nguồn ngữ nghĩa. Nếu xung đột, chỉ rõ cả hai nguồn trước khi chọn cách xử lý.
- Giao diện: E:\7 Project\design-system\README.md. Dùng các bản sao token/font/helper trong frontend repo; runtime không được phụ thuộc đường dẫn ngoài repo.

## Kiến trúc đề xuất và giới hạn sao chép

Mẫu tham khảo đang target net8.0, ASP.NET Core, EF Core SQLite, Swagger và xUnit. Kiểm tra dotnet --info và package đã có trước khi chọn phiên bản. Không tự nâng cấp toàn workspace. Mặc định đề xuất bốn project Module.Domain, Module.Application, Module.Infrastructure, Module.Api và một project test như Finance để tách quy tắc khỏi HTTP/persistence. Nếu khảo sát cho thấy một API project với các folder tương ứng như WMS đủ dùng, trình bày trade-off trong plan rồi chốt cùng Bình. Không thêm MediatR, AutoMapper, generic repository, message broker hoặc microservice framework chỉ để dựng bộ khung.

Mỗi module có database, migrations, cấu hình và seed riêng. Không reference project/DLL, import code trực tiếp hoặc truy vấn database WMS/Finance/PIM khác repo. Unique constraint phải chứa scope nghiệp vụ. Seed chỉ chạy trong môi trường được cho phép, có kiểm tra chống lặp và không ghi đè dữ liệu hiện có. Giữ tên/ID seed để nối frontend, nhưng không sao chép credential thật. Không dùng EnsureDeleted trong startup hoặc test trên DB người phát triển.

Tái sử dụng cách tách DTO/service, migration và relational test của mẫu. Cải thiện các chỗ chưa đủ: policy phân quyền rõ theo action thay vì suy role từ chuỗi URL; audit cùng transaction với thay đổi; không coi custom header là danh tính; không mặc định toàn bộ cổng Hxx đã tồn tại trong WMS/Finance.

## Hợp đồng kỹ thuật và tính đúng

1. DTO riêng, JSON camelCase, enum có giá trị wire ổn định và adapter dịch nhãn ở frontend. Không trả entity EF trực tiếp. Validation 400, chưa đăng nhập 401, sai scope/quyền 403, không thấy tài nguyên trong scope 404, xung đột version/idempotency 409; business hold theo hợp đồng có reasonCode. REST lỗi dùng ProblemDetails có code/correlationId; contract ACK phải đúng schema riêng, không ép ACK vào REST error DTO.
2. Actor, roles, legalEntity/shop/warehouse scope từ principal đã xác thực. Không tin role demo, actor/approvedBy/scope client tự gửi. Kiểm scope ở query, command, download/export và worker. Sử dụng policy theo tài nguyên. Khi cần maker/checker, cùng người không được tự duyệt.
3. Với web hiện có, đề xuất cookie auth cùng origin qua /api và proxy; cookie mỗi module có tên riêng vì cookie localhost không phân biệt theo cổng. Thiết kế CSRF thực sự cho cookie auth, CORS từ allowlist cấu hình, không AllowAnyOrigin kèm credentials. Demo account chỉ Development/test, config không chứa secret thật. Swagger không phải cơ chế phân quyền.
4. ID nguồn là chuỗi; timestamp UTC có Z và giữ riêng occurredAt/recordedAt. Contract tiền là integer amountMinor + currency, VND có đơn vị đồng; quantity contract là chuỗi decimal và domain dùng decimal. Không dùng double cho tiền. Quy định rounding/FX rõ, không cộng khác currency hoặc đoán đơn vị tiền của seed cũ; frontend number vượt safe integer phải qua adapter dạng chuỗi.
5. Command ghi có idempotency key và canonical payload hash phía server. Cùng key/cùng payload trả kết quả cũ; khác payload trả conflict. Thêm business unique keys, transaction và xử lý hai request cạnh tranh; SELECT trước INSERT một mình không đủ.
6. Optimistic concurrency bằng version do server quản lý và expectedVersion/If-Match có quy ước rõ. SQLite không có SQL Server rowversion tự tăng: dùng token/version application-managed được cập nhật nguyên tử. Không cho request thua ghi đè state mới.
7. Domain state, audit và outbox được ghi trong một transaction khi có sự kiện. Inbox unique theo nguồn/message/scope; consumer replay không tác động lần hai. BackgroundService với outbox trong SQLite là đủ cho bản đầu; retry/backoff, trạng thái lỗi và API tra cứu. Không giữ DB transaction trong lúc gọi HTTP xa. Timeout là kết quả chưa biết, phải query hoặc retry cùng key.
8. Contract Hxx schemaVersion=2, đúng kind COMMAND/EVENT theo file schema, đủ correlationId/source/target/legalEntityId và các field bắt buộc. ACCEPTED không đồng nghĩa APPLIED. Copy schema/fixture liên quan vào repo để chạy độc lập; có test ngữ nghĩa ngoài schema. Endpoint transport nội bộ là đề xuất cần chốt trong plan, không khẳng định sibling API đang hỗ trợ.
9. Import preview không ghi nghiệp vụ; server xác định checksum. Commit bám phiên bản preview, kiểm lại quyền và dữ liệu liên quan. Phân loại accepted/duplicate/rejected/pending theo module; tổng phải đối chiếu được. Correction tạo bản ghi mới tham chiếu gốc, không sửa raw evidence; không commit nửa một business aggregate nhiều dòng. CSV export trung hòa formula injection ở text, giữ amountMinor âm hợp lệ là số.
10. Standalone và Connected có single writer theo resource/scope. Cutover có freeze, drain, ID/mapping/open-work manifest, checkpoint, reconciliation, phê duyệt, khóa writer cũ và rollback guard. Không chỉ đổi một boolean ở UI. Có thể dùng adapter giả lập trong test; phải phân biệt contract-test đạt và tích hợp thật đã chạy.
11. Yêu cầu pháp lý trong workbook là input có phạm vi cần chủ nghiệp vụ xác minh, không là kết luận pháp lý đã được kiểm chứng. Dùng policy versioned cho trường bắt buộc, nội dung/consent và quyền; ghi phần chưa được xác nhận, không tự hardcode điều luật/thời điểm mới.

## Nối frontend và kiểm thử

Giữ UI NexusOMS và framework đang có. Gọi HTTP tập trung trong service/adapter; không rải fetch ở component. Có chế độ API và demo rõ ràng; lỗi API không được âm thầm hiện seed rồi báo thao tác thành công. Validation ở UI hỗ trợ người dùng nhưng server là nơi quyết định. Khi bật API, dữ liệu phải tồn tại sau reload/restart, version/conflict phải hiện đúng. Không lấy state Redux/localStorage hoặc dữ liệu role demo làm nguồn có thẩm quyền.

Chạy dotnet build, dotnet test, frontend lint/build và test trình duyệt phù hợp. Integration test dùng WebApplicationFactory và SQLite thật tạm riêng hoặc in-memory connection được giữ mở, có migrations; không thay bằng EF InMemory cho constraint/transaction. Test cả 401/403, sai scope, invalid input, replay, same-key-different-payload, stale version, cạnh tranh thực sự bằng connection/DbContext riêng và restart persistence. Fixture không chứa PII thật. Postman collection + environment mẫu không có secret phải bao phủ happy/error/duplicate/conflict; dùng Postman CLI hoặc Newman nếu có, không tuyên bố đã chạy khi chưa có log.

Bàn giao README chạy độc lập, .env.example/appsettings cấu hình an toàn, migrations/seed, OpenAPI, bảng chuyển trạng thái, ma trận quyền, requirement-to-test map và IMPLEMENTATION_STATUS. Tách rõ Implemented, Tested, Blocked, Deferred; không đánh dấu toàn bộ nghiệp vụ đạt chỉ vì build xanh. Ghi lệnh và kết quả thực tế, cách chạy lại, trạng thái kết nối thật. Trong plan đề xuất API/DTO dưới đây rồi điều chỉnh có lý do khi phát hiện code/schema khác; không coi tên endpoint gợi ý là nguồn nghiệp vụ cao hơn workbook.

## Hiện trạng và mục tiêu module

Repo được phép sửa: E:\7 Project\prototypes\05-growth\Growth. Frontend Vite/React/JavaScript đọc public/mockDatabase.json qua src/services/growthService.js. src/pages/DashboardPage.jsx giữ thay đổi vào localStorage; src/pages/growth/GrowthWorkspace.jsx chứa tám workspace và logic import, scenario, proposal, exception, export. Đọc thêm src/utils/growthData.js, format.js và features/dashboard/dashboardSlice.js. Không chuyển stack sang Next.js/TypeScript chỉ vì backend mẫu dùng công nghệ đó.

Workbook riêng: E:\7 Project\docs\NexusOMS_6_Phan_He_Build (4)\05_Growth.xlsx, BR GRO, MoSCoW build, UAT r2. Bản đầu GRO-F01–F06 và luồng import/exception/access/source switch tối thiểu. Budget/proposal/offer đang có màn demo thuộc Should/Could tương ứng: nếu đưa persistence workflow cơ bản vào lần này thì chỉ rõ trong plan; không mặc định xây hết experimentation/CRM/CLV/subscription/AI. GRO-F11 tự đổi ngân sách/tắt Ads hoặc DSP riêng là ngoài phạm vi.

Đề xuất Growth.*, API /api/growth, backend localhost 5115, frontend 3215. Vite dev proxy /api; khi deploy cần same-origin reverse proxy hoặc CORS/credential rõ, không giả Vite preview tự có proxy production. Chế độ API không được tiếp tục lấy fixture làm nguồn có thẩm quyền.

## Model và quyền sở hữu

- AdAccount(platform, externalId, currency, sourceTimezone), Campaign(platform/account/externalId), SpendObservation/Revision có grain/date/window/source/raw evidence và adjustment reference.
- ConversionEvent giữ platform, measurement source, eventId, event time, raw conversion value; OrderOutcomeProjection theo legalEntity/channel/shop/order/line/version.
- AttributionPolicyVersion, AttributionEvidence/Assignment với signal/window/model/computedAt/weight; RefundOutcomeProjection và Settlement/CostProjection có source version, line references và completeness.
- MetricDefinitionVersion, MetricSnapshot/ReportScope có period/time basis/timezone/FX policy/coverage/unknownCount/dataAge/definitionVersion. Không một field totalRevenue chung cho platform claims và OMS revenue.
- ImportBatch/Row, CampaignMapping, ExceptionCase/Activity, SourceAuthority/Checkpoint, Audit/Inbox/Outbox/idempotency theo luồng. Nếu chốt scope Should thì thêm OfferScenario/CostInputs, Proposal/Review và BudgetPolicy phiên bản; server mới là nơi tính/duyệt.

Roles Growth Analyst, Finance Reviewer, Budget Owner, Admin gợi ý từ UI, nhưng actor là userId thực, không phải chuỗi role. UI hiện so createdBy với role demo: backend phải thay bằng identity và policy để hai người cùng role vẫn được phân biệt, một người đổi role không tự duyệt được.

## Quy tắc chỉ số và dữ liệu

- GRO-BR001–010: campaign key gồm platform/adAccount/externalId; tên chỉ để hiển thị. Grain campaign/adset/ad phải rõ, không cộng total campaign với các child cùng phạm vi. Backfill cùng khóa tạo revision/supersede, không cộng lặp; adjustment âm chỉ khi có source ID/reference hợp lệ.
- Thiếu ngày/nguồn lỗi khác spend = 0 đã xác nhận. Source daily aggregate thiếu timestamp không được giả chuyển ngày timezone chính xác. Multi-currency chỉ gộp khi có FX policy/rate/source/date được xác định; thiếu thì báoUnavailable, không cộng VND/USD.
- GRO-BR011–020: order identity theo channel/shop/source ID, conversion dedup theo platform/source/event ID. Platform conversion value và OMS order revenue giữ riêng; hủy/hoàn/giao thất bại không xóa raw Ads claim. Không gán campaign chỉ vì biết shop; thiếu evidence → Unattributed.
- Attribution giữ policy/model/window/version và time basis cùng scope. Tổng internal weights một order trong cùng model không vượt1, phải kiểm ở transaction kể cả hai request đồng thời. Model chưa có bằng chứng không tạo pseudo-confidence hay tự suy kết luận.
- GRO-BR021–025: platform ROAS = platform attributed revenue / spend cùng scope; internal ROAS = net revenue của các đơn đã gán theo cùng model / spend phù hợp. Spend = 0, missing spend hoặc currency/time/grain không tương thích → metric value=null với reason/status, không Infinity/0 giả hoặc Healthy.
- Contribution trình bày các thành phần: net sales, COGS, seller-funded voucher, platform/commission fees, seller shipping, Ads/booking/live theo policy allocation có phiên bản. Định nghĩa net sales đã trừ khoản nào để không trừ voucher/refund/fee hai lần. Thiếu COGS/fee/refund/settlement → Provisional/Insufficient kèm coverage, không coi unknown là0 hoặc lợi nhuận chốt.
- Input scenario tiền VND nguyên/amountMinor, phép tính bằng integer/decimal an toàn trên server; kết quả browser chỉ là preview. Dữ liệu fixture là giả lập, seed phải giữ nhãn DEMO.
- GRO-BR026–030: policy dữ liệu cá nhân/consent/allowed attributes theo scope được xác nhận; không log PII raw hoặc gửi dữ liệu quảng cáo thật. Không xây live marketing connector hoặc tự gửi email/SMS/quảng cáo.

## Luồng vận hành và API gợi ý

GET /reports/performance, /reports/daily-series, /reports/attribution và /reports/export theo legalEntity/shop/channel/period/currency/model. Response gồm value/status/reason, coverage/dataAge/source/definitionVersion/snapshotAt; không chỉ trả một số tổng.
GET/POST /ad-accounts, /campaign-mappings; POST /spend/imports/preview, /imports/{id}/commit; GET /imports, /imports/{id}/rows/error-file. Parse/column mapping/checksum/row errors được server xác minh; không nhận acceptedCount/contribution do browser tự tính là kết quả.
POST /conversions/ingest, /attribution/evaluate và /attribution/assign theo quyền; GET /orders/outcomes projection. Các request connected có principal Integration đúng scope.
GET/POST /exceptions; transition giữ owner/due/evidence/history/verifiedOutcome. WaitingExternal được giữ cho case chưa có phản hồi; Executed hoặc ticket sent không tự thànhVerified/Closed.
GET /sources/status; POST /source-switches/precheck, /freeze, /reconcile, /approve, /activate. Single writer, versioned mapping và checkpoint/open work là dữ liệu server, không chỉ phase useState.
Nếu Should được duyệt: GET/POST /offers/scenarios, POST /offers/scenarios/{id}/evaluate; GET/POST /proposals, /proposals/{id}/review; policy sample threshold/minSpend/window/budget. Approved chỉ là review decision, không phát Ads command; thiếu coverage/sample/guardrail không được duyệt scale. Bỏ qua/từ chối có lý do và thời điểm review lại.

Nối growthService thành facade HTTP cho từng workspace; có thể tạo response adapter khớp shape meta/report/attribution/offers/proposals/imports/exceptions/sources/exports đang dùng. Không chỉ trả toàn bộ mockDatabase.json từ một endpoint rồi gọi đó là backend. Quyền/filter được áp dụng trước query/aggregation/export. localStorage chỉ giữ preference/draft không có thẩm quyền; migration local draft cần explicit import/validation, không mang các quyết định APPROVED giả từ trình duyệt vào DB.

## Handoff

H07 OrderOutcomeUpdated, H12 RefundOutcome, H13 SettlementOutcome là inbound EVENT v2. Inbox và projection versioned theo order/line/settlement, không nhận sự kiện cũ để ghi đè dữ liệu mới. Không cộng lại order revenue mỗi lần nhận outcome revision; refund allocation có source identity để không trừ hai lần.

H13 thiếu COGS giữ provisional; FULLY_MATCHED cần bankTxnIds và variance đúng policy trong contract; Growth không tự xác nhận bank hay post journal. Refund không sửa stock. Hai API mẫu chưa nhất thiết phát đủ Hxx; test fixture/stand-in và ghi gap tích hợp thật. Mọi báo cáo/worker giữ same legalEntity/shop/channel scope như ingest.

## Test nghiệm thu

1. GRO-SA/IT-08: spend = 0 hoặc chưa có spend + có revenue nhưng không mapping → ROAS là Unavailable, revenue ở Unattributed, không Healthy. Thiếu COGS không trả final profit.
2. Cùng ngày/campaign có total campaign và adset child → không double-count. Missing day khác confirmed0; daily source timezone không bị dịch ngày sai. FX thiếu → không gộp đa tiền tệ.
3. Backfill revision, conversion duplicate và H07/H12/H13 replay không tạo tác động hai lần. Cùng key khác payload409. Out-of-order projection giữ version đúng và audit quyết định.
4. Attribution weights hai request cạnh tranh vẫn<=100%; không gán theo shopName hoặc tên campaign. Internal vs platform revenue/ROAS có test số cụ thể và các scope khác nhau.
5. GRO-IM preview readonly; commit rows atomic theo business key, lỗi giữ evidence; source mode/writer kiểm ở server. GRO-EX ticket chưa verified vẫn mở. GRO-SC chặn shopB ở list/aggregation/export. GRO-SW giữ open cases/checkpoint và khóa writer cũ.
6. Nếu làm proposal: user A tạo, A đổi role vẫn không tự duyệt; user B cùng role phù hợp có thể review theo policy; thiếu sample không được scale. Không HTTP request ghi tới Ads thật.
7. Browser API mode: import batch → report/coverage cập nhật → scenario/proposal/exception trong scope đã duyệt → reload giữ dữ liệu. API unavailable hiển thị lỗi và không báo lưu thành công nhờ localStorage. Kiểm desktop/mobile và legend không bị cắt.

Trả plan với định nghĩa chỉ số, nguồn/tử-mẫu/grain/timezone/currency, scope Must và Should được đề xuất, endpoint/DTO, migration fixture/localStorage, matrix quyền và test trước khi viết code; chờ Bình xác nhận.
