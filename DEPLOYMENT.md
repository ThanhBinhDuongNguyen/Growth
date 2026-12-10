# Triển khai độc lập Growth

## Cấu hình

- Cấp cấu hình backend qua `APP_CONFIG_ENV_FILE`, mặc định `.env.production.local` đã được bỏ qua trong Git. Khi triển khai qua công cụ quản lý container, cấp các khóa tương đương từ kho bí mật.
- Tài khoản và phạm vi ban đầu cần `OperatorAccounts__0__Username`, `OperatorAccounts__0__PasswordHash`, `OperatorAccounts__0__Roles__0=Admin`, `OperatorAccounts__0__LegalEntity`, `OperatorAccounts__0__Shop`, `OperatorAccounts__0__Channel`. Tăng chỉ số `__0__` để bổ sung tài khoản.
- `PasswordHash` dùng định dạng ASP.NET Core Identity PasswordHasher V3. Tạo hash bằng `new PasswordHasher<string>().HashPassword(username, password)` trong một công cụ nội bộ có nhập mật khẩu ẩn. Chỉ cấp hash qua cấu hình backend.
- Đặt `APP_TLS_CERT_FILE` trỏ tới chứng chỉ backend PKCS12 trên host. Cấp `Kestrel__Certificates__Default__Password` trong cấu hình backend. Đặt reverse proxy HTTPS chuyển `/api/` tới cổng TLS backend `5415` và các tuyến khác tới frontend. Giữ nguyên host công khai khi proxy và xác minh chứng chỉ backend. Cả hai cổng bind loopback mặc định.
- Dùng một replica backend với volume bền vững `/app/data`. Lưu cùng volume cả dữ liệu và khóa phiên. Sao lưu trước khi cập nhật, và khôi phục thử vào volume riêng. Nếu sao lưu ở mức file, dừng backend trước khi sao chép toàn bộ volume để giữ nhất quán các file SQLite.

```powershell
docker compose -f docker-compose.yml -f compose.production.yaml config --quiet
docker compose -f docker-compose.yml -f compose.production.yaml up -d --build --wait
docker compose -f docker-compose.yml -f compose.production.yaml ps
```

## Nghiệm thu

Kiểm tra endpoint backend `/health` trả 200. Mở frontend qua HTTPS. Kiểm tra đăng nhập thành công với tài khoản đã cấp, đăng nhập sai bị từ chối, và dữ liệu vẫn còn sau khi khởi động lại backend.

Đặt biến Compose `GROWTH_DEMO_LOGIN=false` trước khi build. Tạo tài khoản Growth Analyst và Finance Reviewer khác nhau. Nhập CSV, lập kịch bản, tạo đề xuất và dùng tài khoản khác để review.

## Phần cần cấu hình thêm

Đặt cả `ProposalRules__MinimumSpendMinor` và `ProposalRules__MinimumSampleSize` khi muốn đánh giá điều kiện mẫu. Growth đếm đơn đã thanh toán hoặc hoàn tất và chi tiêu Ads VND từ dữ liệu đã nhập trong 30 ngày UTC. Nếu thiếu một ngưỡng, đề xuất vẫn hiện thiếu mẫu. Người duyệt vẫn phải độc lập với người tạo.

Chi tiêu và dữ liệu nguồn có thể nhập CSV. Cần kết nối riêng để nhận dữ liệu hoặc gửi lệnh tối ưu tự động.
