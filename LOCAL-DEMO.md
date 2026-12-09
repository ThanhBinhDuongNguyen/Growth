# Growth: dữ liệu test local

Tại thư mục repo, chạy:

```cmd
START-LOCAL.cmd
```

Lệnh mở hai cửa sổ FE/BE. Đợi backend báo Now listening, rồi mở http://localhost:3215.
Nếu đã chạy phiên bản cũ, dừng các terminal cũ bằng Ctrl+C trước khi chạy launcher.
Có thể chạy `start-backend.cmd` và `start-frontend.cmd` ở hai tab CMD riêng.
API: http://localhost:5115. Yêu cầu .NET SDK 10, Node/npm; lần cài dependency đầu cần mạng.

## Tài khoản, scope và dữ liệu

Frontend API tự dùng tài khoản demo analyst. Có thể chuyển Finance Reviewer/Budget Owner/Admin ở thanh công cụ.
**Chọn kỳ 30 ngày gần nhất**, shop SHOP-DEMO, kênh TIKTOK.

Bổ sung 90 dòng chi phí ADS/BOOKING/LIVE, 6 campaign, 30 đơn snapshot, 24 conversion và 24 attribution.
6 đơn thiếu attribution được giữ nguyên để kiểm tra Unattributed. Dữ liệu tháng 11 cũ không bị đổi ngày.
API hiện cấp scope local SHOP-DEMO/TIKTOK; bộ demo mới dùng scope này. Chưa mở rộng quyền sang shop/kênh khác.
Đã bỏ kỳ API frontend cố định; backend report/attribution mặc định 30 ngày gần nhất.
Seed chỉ chạy một lần, nên khi kiểm tra lại sau nhiều ngày, các dòng cũ có thể rơi ra ngoài kỳ 30 ngày.

Offer/Booking/Live scenarios và Đề xuất tối ưu hiện lưu qua Growth API trong scope đang đăng nhập. Kịch bản lưu dạng DRAFT; thiếu cấu phần tiền thì contribution trả `null`. Đề xuất yêu cầu mã bằng chứng, bắt đầu ở PROPOSED, và chỉ Finance Reviewer/Budget Owner/Admin khác người tạo được duyệt hoặc từ chối. Lý do từ chối là bắt buộc.
Ngưỡng mẫu và chi tiêu tối thiểu chưa cấu hình nên mọi đề xuất vẫn có coverage `INSUFFICIENT`. Duyệt chỉ ghi nhận quyết định nội bộ, không gửi hoặc đổi ngân sách trên nền tảng quảng cáo. COGS/settlement/refund chưa tự nhập từ hệ thống khác, nên contribution có thể vẫn chưa đủ dữ liệu.

Để xem fixture UI cũ, đặt `VITE_GROWTH_DATA_MODE=demo` và chạy npm run dev trong frontend; chọn kỳ 01-16/11/2026. Các thao tác ở chế độ này chỉ lưu local, không phải backend API.

## Cách seed hoạt động

- Chỉ bộ demo mới khi Development **và** `DemoData__Enabled=true`. Launcher đã đặt hai giá trị này.
- Marker `ui-demo-v1` ngăn tạo lại dữ liệu sau restart. Không reset DB và không đổi ngày lịch sử mỗi lần chạy.
- `DEMO-*` / `UI-DEMO-*` nhận diện dữ liệu giả lập. Các backend chưa tự đồng bộ liên phân hệ; SKU/mã tham chiếu giúp đối chiếu thủ công, không chứng minh đã có tích hợp live.
- Tắt flag chỉ ngăn nạp vào DB mới, không xóa dữ liệu đã nạp. Muốn test từ đầu, dùng ConnectionStrings/DataPath trỏ DB khác; không xóa DB đang dùng.
- Production không nạp bộ demo mới, kể cả flag bật. Các seed nhỏ có sẵn trước đó vẫn theo hành vi gốc của repo.
- Source và lệnh chạy đều nằm trong repo này; clone repo riêng không cần đường dẫn ngoài repo để seed.

Development dùng `backend/Growth.Api/growth.local.db`, đã được Git ignore. File growth.db lịch sử đang tracked được khôi phục dữ liệu trước khi seed; không chứa bộ UI-DEMO mới.
