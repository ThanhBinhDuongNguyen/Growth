## Chay local voi du lieu demo

Xem [LOCAL-DEMO.md](LOCAL-DEMO.md). Chay `START-LOCAL.cmd` de mo FE/BE voi dung cong va nap demo mot lan.

# Growth

Prototype Growth gồm frontend React/Vite và API .NET 10, dùng SQLite cục bộ. Backend API là chế độ mặc định; fixture chỉ bật rõ ràng bằng `VITE_GROWTH_DATA_MODE=demo`.

## Chạy local

Mở hai terminal tại thư mục `Growth`:

```powershell
dotnet restore .\Growth.sln
dotnet run --project .\backend\Growth.Api\Growth.Api.csproj --launch-profile Growth.Api
```

API chạy tại `http://localhost:5115`; Swagger ở `/swagger` khi `Development`. Terminal thứ hai:

```powershell
cd .\frontend
npm install
npm run dev
```

Vite chạy tại `http://localhost:3215` và proxy `/api` cùng `/internal` tới API. Đăng nhập demo bằng account picker trong giao diện. Tài khoản demo chỉ để phát triển; không bật demo login trên môi trường dùng thật.

## Cấu hình dữ liệu

- `ConnectionStrings:GrowthDb` điều khiển SQLite; mặc định `growth.db` theo working directory của API.
- Migrations chạy khi khởi động. Seed giả lập `DEMO` chỉ được thêm trong Development và khi database chưa có dữ liệu.
- API mode không fallback sang fixture khi API lỗi. Dữ liệu cache trình duyệt chỉ phục vụ preference/draft ở demo mode; thao tác nghiệp vụ đi qua API.
- Muốn xem fixture, tạo `frontend/.env.local` với `VITE_GROWTH_DATA_MODE=demo`, rồi khởi động lại Vite. Xóa biến để quay về API mode.
- Khi deploy, cần cùng origin/reverse proxy cho API hoặc cấu hình CORS + credentials/CSRF phù hợp; Vite proxy chỉ dùng khi phát triển.

## Chạy bằng container

Từ thư mục gốc, chạy `docker compose up --build`. Nginx phục vụ frontend tại `http://127.0.0.1:3215` và chuyển `/api` cùng `/internal` tới backend; API cũng được công bố cục bộ tại `http://127.0.0.1:5115`. SQLite nằm trong volume `growth-data`. Compose cục bộ mặc định dùng `Development` và `GROWTH_DEMO_LOGIN=true` để bản frontend đã build có thể mở phiên demo. Môi trường thật dùng `Production`, build với `GROWTH_DEMO_LOGIN=false` và cấu hình identity/secret riêng.

## Dữ liệu demo

Khi backend chạy trong Development, database rỗng sẽ được seed dữ liệu demo. Nếu database Growth đã có seed gốc `SPEND-DEMO`, lần khởi động kế tiếp sẽ bổ sung 16 dòng spend theo ngày và 3 campaign mẫu (tổng 1.301.000 VND) một lần; dữ liệu khác không bị xóa. Dữ liệu bổ sung có ID `DEMO-SPEND-*`, dùng để xem daily series, campaign breakdown và kiểm tra import/batch workflow.

## Lệnh kiểm tra

```powershell
dotnet build .\Growth.sln
dotnet test .\Growth.sln
cd .\frontend
npm run lint
npm run build
```

Tình trạng triển khai và các giới hạn hiện tại: [docs/IMPLEMENTATION_STATUS.md](docs/IMPLEMENTATION_STATUS.md).
