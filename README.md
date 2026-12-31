<div align="center">

# English Center

### Hệ thống quản lý trung tâm Tiếng Anh

Ứng dụng web React và API .NET theo kiến trúc Modular Monolith, tổ chức nghiệp vụ thành các module độc lập.

![.NET](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-Npgsql-4169E1?style=flat-square&logo=postgresql&logoColor=white)
![Kiến trúc](https://img.shields.io/badge/Kiến_trúc-Modular_Monolith-167D63?style=flat-square)
![Trạng thái](https://img.shields.io/badge/Trạng_thái-Sẵn_sàng_demo-167D63?style=flat-square)

[Demo](#demo-đồ-án) · [Bắt đầu](#bắt-đầu) · [Kiến trúc](#kiến-trúc) · [API](#api) · [Kiểm thử](#kiểm-thử) · [Đóng góp](#đóng-góp)

</div>

---

## Tổng quan

English Center quản lý tài khoản, lớp học, lịch học, ghi danh, điểm danh, bài tập, học phí và thông báo. Giao diện phân quyền theo bốn vai trò: **Admin**, **Giáo vụ** (`Staff`), **Giáo viên** (`Teacher`) và **Học viên** (`Student`).

**Luyện tập AI** dành cho học viên tại `/ai-practice`: nhập câu, kiểm tra lại bản chép lời trước khi sửa ngữ pháp hoặc nhận ước tính phát âm cả câu. Kết quả chỉ hiển thị trong phiên. Xem [cấu hình Python và Docker trên VPS](ai/service/README.md) và [đối chứng 7 cấu hình trên Kaggle](ai/training/README.md). Dịch vụ này là tùy chọn; API trả `503` khi chưa cấu hình khóa.

Dự án sử dụng **một ứng dụng triển khai, nhiều module nghiệp vụ**. Mỗi module có ranh giới dữ liệu và các tầng riêng, giúp các thành viên phát triển song song mà vẫn giữ khả năng kiểm thử và tích hợp.

## Demo đồ án

**Web trình bày:** [englishcenter.nguyenvudung.id.vn](https://englishcenter.nguyenvudung.id.vn/). Liên hệ nhóm để nhận tài khoản demo theo vai trò.

| Vai trò | Luồng trình bày |
|---|---|
| Admin | Mở **Tổng quan** để xem thống kê trung tâm, số lớp hoạt động và công nợ học phí. |
| Giáo vụ | Tra cứu học viên, lớp, ghi danh và hóa đơn. |
| Giáo viên | Mở **Bài tập**, chọn lớp phụ trách và tải PDF từ bài nộp của học viên. |
| Học viên | Mở **Bài tập của tôi**, xem bài đã công bố và tải PDF từ bài nộp của mình. |

Trên VPS, hồ sơ và bài nộp được lưu trong PostgreSQL; tệp đính kèm nằm trong Cloudflare R2. Để minh họa luồng tải tệp, mở PDF từ bài nộp trên web và đối chiếu object trong bucket R2 tại `files/demo-v1/` bằng tài khoản Cloudflare được cấp quyền. Bucket giữ riêng tư; ứng dụng cấp URL tải có thời hạn sau khi kiểm tra quyền.

## Trạng thái

| Phạm vi | Hiện trạng |
|---|---|
| Nền tảng | Solution 5 module, Event Bus in-memory, DbContext/schema riêng, Swagger, health endpoint |
| Identity | Đăng nhập, làm mới và thu hồi phiên, đổi mật khẩu, quản lý tài khoản và hồ sơ cá nhân theo quyền |
| Academic | Quản lý lớp, lịch học/lịch dạy, điểm danh, tài liệu, bài tập, đề thi, chấm điểm và luyện tập |
| Enrollment → Finance | Ghi danh theo sĩ số và điều kiện lớp, lập hóa đơn theo ghi danh, theo dõi học phí và thanh toán |
| MediaNotification | Lưu tệp qua URL ký, thông báo, bảng tin lớp, phản hồi và câu hỏi thường gặp |
| Docker và CI/CD | Docker Compose, GitHub Actions, GHCR và Jenkins; xem [phạm vi kiểm chứng](#cicd-và-giới-hạn-kiểm-chứng) |

**Cập nhật giao diện:** Ảnh đại diện trên thanh bên đồng bộ sau khi lưu hồ sơ và hiển thị biểu tượng mặc định nếu ảnh không tải được. Khi tải ảnh bị lỗi kết nối hoặc quá hạn, giao diện báo rõ hồ sơ chưa được lưu. Màn đăng nhập có nút **Hiện/Ẩn mật khẩu**; Giáo vụ và Admin có nút **Tìm lớp học** cùng ba chế độ lịch: **Lịch học**, **Tạo lịch học** và **Thêm nhiều buổi từ lịch**.

## Kiến trúc

```mermaid
flowchart TB
    Client[Ứng dụng khách / Swagger] --> Host[EnglishCenter.Api]
    Host --> Identity[Identity]
    Host --> Academic[Academic]
    Host --> Enrollment[Enrollment]
    Host --> Finance[Finance]
    Host --> Media[MediaNotification]
    Identity <--> Bus[Event Bus in-memory]
    Academic <--> Bus
    Enrollment <--> Bus
    Finance <--> Bus
    Media <--> Bus
    Identity --> IDB[(identity)]
    Academic --> ADB[(academic)]
    Enrollment --> EDB[(enrollment)]
    Finance --> FDB[(finance)]
    Media --> MDB[(media_notification)]
```

Các khối dữ liệu biểu diễn **schema riêng trong PostgreSQL**, không phải năm máy chủ database. Sơ đồ mô tả ranh giới kiến trúc; không khẳng định mọi luồng nghiệp vụ đã được triển khai.

| Module | Trách nhiệm | Schema |
|---|---|---|
| Identity | Tài khoản, xác thực, vai trò | `identity` |
| Academic | Lớp, lịch, điểm danh, bài tập, bài nộp và điểm | `academic` |
| Enrollment | Ghi danh, giới hạn vi phạm, cảnh báo, hẹn test | `enrollment` |
| Finance | Học phí và hóa đơn | `finance` |
| MediaNotification | Lưu file, thông báo, phản hồi và nội dung hỗ trợ | `media_notification` |

**Nguyên tắc thiết kế**

- Mỗi module có `Domain`, `Application`, `Infrastructure`, `Api` và `Contracts`.
- Controller gọi Application; nghiệp vụ không đặt trong controller.
- Module sở hữu DbContext, schema và migration của mình; không join hoặc truy vấn chéo schema.
- Giao tiếp liên module qua integration event hoặc contract công khai tối thiểu, không tham chiếu implementation của nhau.
- Architecture test kiểm tra ranh giới và tham chiếu project.
- Event Bus hiện chạy trong tiến trình, chưa có cơ chế giao nhận bền vững hay outbox.

## Cấu trúc

```text
.
├── src/
│   ├── BuildingBlocks/             # Domain primitives, Event Bus, role/claim
│   ├── Host/
│   │   └── EnglishCenter.Api/      # Điểm khởi động, Swagger, middleware
│   └── Modules/
│       ├── Identity/
│       ├── Academic/
│       ├── Enrollment/
│       ├── Finance/
│       └── MediaNotification/
├── tests/
│   ├── EnglishCenter.ArchitectureTests/
│   ├── EnglishCenter.Academic.Tests/
│   ├── EnglishCenter.BuildingBlocks.Tests/
│   └── EnglishCenter.IntegrationTests/
├── frontend/                      # Web React, TypeScript và Vite
├── Directory.Build.props
├── Directory.Packages.props        # Quản lý phiên bản NuGet tập trung
├── Dockerfile
├── compose.yaml                    # API, PostgreSQL 17; storage R2 bên ngoài
├── compose.minio.yaml              # Stack MinIO riêng, chỉ local/test
├── Jenkinsfile
├── .github/workflows/ci.yml
├── scripts/ci-smoke.sh
├── EnglishCenter.sln
└── global.json                    # Quy định .NET SDK
```

## Bắt đầu

### Yêu cầu

- Git và **.NET SDK 10.0.400** hoặc phiên bản tương thích theo `global.json`.
- PostgreSQL 17 để chạy các luồng nghiệp vụ với dữ liệu thật.
- Node.js 22 để chạy frontend trực tiếp.
- Docker Engine/Desktop và Docker Compose v2 nếu chạy bằng container.
- EF CLI 10.x nếu quản lý migration bằng dòng lệnh. Khởi tạo qua host không yêu cầu EF CLI.

### Chạy Swagger và kiểm tra nền tảng

```bash
git clone https://github.com/nguyenvudung365-commits/english-center.git
cd english-center
dotnet restore EnglishCenter.sln
dotnet build EnglishCenter.sln -c Release
dotnet run --project src/Host/EnglishCenter.Api
```

| Địa chỉ local | Mục đích |
|---|---|
| http://localhost:5080/swagger | Tài liệu API tương tác trong Development |
| http://localhost:5080/health | Kiểm tra host đang phục vụ yêu cầu |
| http://localhost:5080/api/identity/ping | Kiểm tra đăng ký module Identity |

Mặc định host không chạy migration lúc khởi động, nên Swagger và ping có thể hoạt động khi chưa cấu hình database. `/health` là kiểm tra hoạt động của host, **chưa kiểm tra kết nối PostgreSQL hay R2/S3**. Endpoint nghiệp vụ cần database đã khởi tạo.

### Chạy giao diện web

Khi API đang chạy ở cổng `5080`, mở terminal khác từ thư mục gốc:

```bash
cd frontend
npm ci
npm run dev
```

Mở địa chỉ Vite in ra. Vite chuyển `/api` sang `http://127.0.0.1:5080`. Xem thêm [hướng dẫn frontend](frontend/README.md).

### Khởi tạo Identity và admin

Tạo database `english_center` trong PostgreSQL, sau đó đặt biến môi trường trong PowerShell dùng để chạy API:

```powershell
$env:ConnectionStrings__Default = 'Host=localhost;Port=5432;Database=english_center;Username=<db-user>;Password=<db-password>'
$env:Jwt__SigningKey = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(48))
$env:Identity__InitializeDatabase = 'true'
$env:Academic__InitializeDatabase = 'true'
$env:Identity__BootstrapAdmin__Email = 'admin@example.test'
$env:Identity__BootstrapAdmin__FullName = 'Administrator'
$env:Identity__BootstrapAdmin__Password = (Get-Credential -UserName $env:Identity__BootstrapAdmin__Email -Message 'Nhap mat khau admin it nhat 8 ky tu').GetNetworkCredential().Password
dotnet run --project src/Host/EnglishCenter.Api
```

Thay placeholder bằng cấu hình local. Hai biến InitializeDatabase cho phép chạy migration của Identity và Academic. Identity tạo admin nếu email chưa tồn tại; nếu đã là Admin thì giữ nguyên tài khoản/mật khẩu; nếu email thuộc role khác, bootstrap báo lỗi thay vì nâng quyền. Sau lần đầu có thể bỏ cả biến email và mật khẩu bootstrap.

<details>
<summary><strong>Các biến cấu hình</strong></summary>

| Biến | Giá trị mặc định / yêu cầu |
|---|---|
| `ConnectionStrings__Default` | Connection string PostgreSQL của môi trường chạy |
| `Jwt__SigningKey` | Ít nhất 32 byte UTF-8; bắt buộc ngoài Development |
| `Jwt__Issuer` | `EnglishCenter` |
| `Jwt__Audience` | `EnglishCenter` |
| `Jwt__AccessTokenMinutes` | `15`, cho phép 1–60 phút |
| `Jwt__RefreshTokenDays` | `7`, cho phép 1–30 ngày |
| `Identity__InitializeDatabase` | `false`; bật để chạy migration khi khởi động |
| `Academic__InitializeDatabase` | `false`; bật để chạy migration Academic và seed danh mục khóa học mẫu |
| `Identity__BootstrapAdmin__Email` | Tùy chọn, email admin đầu tiên |
| `Identity__BootstrapAdmin__FullName` | `Administrator` |
| `Identity__BootstrapAdmin__Password` | 8–128 ký tự khi cấu hình bootstrap |

Development tự sinh signing key trong bộ nhớ nếu chưa có cấu hình. Token cũ không còn hợp lệ sau khi restart với key mới. Môi trường triển khai phải cấp key ổn định bằng secret/environment; không đưa key hoặc mật khẩu thật vào Git. .NET không tự nạp file `.env`.

</details>

### Chạy bằng Docker Compose

**Mặc định dùng Cloudflare R2**, không chạy MinIO. Tại thư mục gốc, nếu chưa có `.env`, sao chép mẫu rồi điền cấu hình thật (không ghi đè file đang dùng):

```powershell
Copy-Item .env.example .env
```

Trong `.env`, cấu hình `POSTGRES_PASSWORD`, `JWT_SIGNING_KEY` (ít nhất 32 byte UTF-8), `MEDIA_STORAGE_ENDPOINT`, `MEDIA_STORAGE_PUBLIC_ENDPOINT`, `MEDIA_STORAGE_BUCKET` và cặp R2 **Access Key ID / Secret Access Key** qua `MEDIA_STORAGE_ACCESS_KEY`/`MEDIA_STORAGE_SECRET_KEY`. Hai endpoint dùng cùng S3 API HTTPS từ Cloudflare, ví dụ `https://<ACCOUNT_ID>.r2.cloudflarestorage.com`, **không thêm tên bucket**, không dùng domain website hoặc `r2.dev`. Region là `auto`. Token chỉ có Object Read & Write cho bucket cần dùng; không dùng Token value thay Secret Access Key. Bucket giữ private; cấu hình CORS trên Cloudflare cho đúng origin của web để trình duyệt có thể tải tệp trực tiếp.

Nếu cần admin đầu tiên, đặt thêm `BOOTSTRAP_ADMIN_EMAIL` và `BOOTSTRAP_ADMIN_PASSWORD` (8–128 ký tự). Đây là mật khẩu website riêng, không phải mật khẩu email/VPS. Không commit `.env` hoặc secret thật. Cả hai stack Compose bật migration Identity, Academic, Enrollment, Finance và MediaNotification; không cần override Academic.

```bash
docker compose --env-file .env -f compose.yaml -f compose.web.yaml config --quiet
docker compose --env-file .env -f compose.yaml -f compose.web.yaml up -d --build --wait
docker compose --env-file .env -f compose.yaml -f compose.web.yaml ps
```

**Nút Hỗ trợ đăng nhập:** Đặt `VITE_SUPPORT_ZALO_URL` và `VITE_SUPPORT_EMAIL` trong file môi trường dùng bởi Compose (ví dụ `.env.demo`) hoặc trong `frontend/.env.local` khi chạy Vite trực tiếp, rồi build lại web hoặc khởi động lại Vite. Chỉ dùng email liên hệ công khai và link HTTPS Zalo đã được đồng ý công khai (`zalo.me`, `oa.zalo.me` hoặc `https://zaloapp.com/qr/p/<mã>`). Link QR có thể chỉ hiện trang chủ Zalo trên máy tính. Đây là cấu hình công khai lúc build; image đã build không đọc các biến này khi khởi động. Nút mở kênh liên hệ, không tự đặt lại mật khẩu.

- API health: `http://localhost:5080/health`; Compose chạy **Production nên không bật Swagger**.
- Web: `http://127.0.0.1:8088`, proxy `/api/` nội bộ. VPS dùng Caddy/HTTPS đến cổng này; Cloudflare Full (strict). Có thể bỏ overlay `compose.web.yaml` khi chỉ cần backend.
- PostgreSQL chỉ dùng mạng nội bộ Compose; API/web bind `127.0.0.1`. R2 là dịch vụ bên ngoài, không có container/cổng MinIO. Health không thay thế kiểm chứng upload-confirm-download.
- Database nằm trong volume `postgres-data`, file nằm ở bucket R2. Giữ nguyên project name khi cập nhật. Với VPS đã dùng `compose.vps.yaml`, project `english-center` và volume `english-center_postgres-data`, **không đổi lệnh triển khai hoặc tên project tùy tiện**. Bản sửa repo không tự cập nhật VPS, không chuyển file MinIO cũ sang R2.
- Dừng bằng `docker compose --env-file .env -f compose.yaml -f compose.web.yaml down`; không thêm `--volumes` nếu cần giữ dữ liệu. Giữ nguyên mật khẩu database/JWT qua các lần deploy, sao lưu database trước khi thay cấu hình đang chạy.

#### Giới hạn đăng nhập sau proxy

Giới hạn vẫn là 20 yêu cầu xác thực/phút/IP. Mặc định API dùng IP kết nối trực tiếp. Chỉ bật IP chuyển tiếp khi đã xác minh từng chặng:

1. Caddy phải chuyển IP khách đã xác minh; nếu đứng sau Cloudflare, chỉ tin header IP khách từ các dải IP Cloudflare chính thức. Không chuyển tiếp nguyên header do trình duyệt gửi.
2. Giữ cổng web ở loopback. Xác minh địa chỉ ngang hàng mà Nginx thực sự thấy khi Caddy kết nối, rồi mount tệp `.conf` chỉ đọc vào `/etc/nginx/trusted-ingress/` của web. Nội dung dùng `set_real_ip_from <IP-ngang-hang-cua-Caddy>;`, không dùng cả subnet. Nginx sẽ ghi đè `X-Forwarded-For` khi gửi sang API.
3. Cố định IP nội bộ của container web trong cấu hình VPS. Đặt `LMS_TRUSTED_WEB_IP` nếu dùng `compose.web.yaml`, hoặc đặt `ForwardedHeaders__TrustedProxies__0` trực tiếp trên service `api` nếu dùng Compose riêng. Giá trị là IP web mà API thực sự thấy, không phải IP công cộng. API chỉ đọc một chặng từ IP đã khai báo; không dùng `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`.

Kiểm riêng hai IP khách trong môi trường cô lập trước khi áp dụng lên VPS. Nếu không xác minh được chuỗi proxy, để cấu hình tin cậy trống; không tắt giới hạn đăng nhập.

#### MinIO chỉ dành cho local/test

Nếu chưa có R2, sao chép `.env.minio.example` thành `.env.minio` (chỉ khi file chưa tồn tại), điền secret mới dành riêng cho local, rồi chạy **file độc lập thay cho `compose.yaml`**, với project khác để không đụng database triển khai:

```bash
docker compose --env-file .env.minio --project-name english-center-local -f compose.minio.yaml -f compose.web.yaml up -d --build
```

MinIO API/console chỉ bind loopback `9000`/`9001`. API chờ `minio-init` tạo bucket private và user app theo prefix, không dùng root credentials. Nếu đổi `MINIO_PORT`, đổi `MEDIA_STORAGE_PUBLIC_ENDPOINT` tương ứng. Không dùng `compose.minio.yaml` làm overlay của bản R2; không dùng credentials hay database VPS cho test. Khi chạy song song phải đổi API/web/MinIO ports để tránh trùng.

### CI/CD và giới hạn kiểm chứng

| Thành phần | Phạm vi cấu hình hiện có |
|---|---|
| GitHub Actions | Build/test .NET và web, kiểm tra PostgreSQL/MinIO. Chỉ push vào `main` mới xuất bản cặp image đã kiểm tra lên GHCR và lưu hai digest trong lượt CI. |
| `scripts/ci-smoke.sh` | Stack tạm qua `compose.minio.yaml`, không nạp `.env` triển khai; kiểm tra health, bootstrap admin, login, tạo Student, logout và refresh token bị thu hồi; dọn riêng stack/volume tạm khi kết thúc |
| Jenkins | Chỉ triển khai cặp image theo digest của đúng commit `main` đã qua CI. Không build/test trên VPS, không cần .NET SDK hay máy thứ hai. |

#### Bật auto-deploy Jenkins → VPS

1. Dùng job **Multibranch Pipeline** với nguồn **Git** của repo, lọc chỉ `main`, không chạy PR/fork. Bảo vệ `main` bằng PR review. Bật **Scan Multibranch Pipeline Triggers → Periodically if not otherwise run** mỗi 5 phút. Không mở cổng Jenkins hay cấu hình webhook công khai. Có thể hủy build cũ đang chờ `dotnet10-docker`.
2. Gắn nhãn `english-center-production` cho node Linux trên chính VPS, có Bash, Git, GitHub CLI (`gh`), `jq` và Docker Compose hỗ trợ `up --wait`. Dùng workspace riêng, không dùng thư mục stack. Quyền Docker tương đương quyền root: chỉ cho job production tin cậy chạy trên node; nhãn không phải ranh giới bảo mật.
3. Tạo hai credential trong phạm vi job/folder production: **Secret file** `english-center-deploy-env` từ cấu hình VPS hiện tại (giữ nguyên JWT, PostgreSQL, R2 và cổng); **Secret text** `english-center-actions-read` từ token fine-grained có quyền **Actions: Read** cho repo này. Nếu package GHCR private, đăng nhập GHCR bằng token riêng `read:packages` cho đúng tài khoản chạy Docker trên node. Không gửi hoặc commit token và `.env`.
4. Đặt `ENGLISH_CENTER_VPS_PROJECT_NAME` và `ENGLISH_CENTER_VPS_COMPOSE_FILES` trên node. Tên project mặc định là `english-center` nếu không khai báo. Dùng project và file Compose của stack đang được Caddy phục vụ; nếu là stack riêng, nhập đường dẫn tuyệt đối theo thứ tự, cách nhau bằng `:`. Script tự thêm `compose.release.yaml` để ghi đè riêng image `api`/`web`. PostgreSQL phải healthy và đang gắn đúng volume `<project>_postgres-data`. API/web dùng health check của image nếu Compose không khai báo riêng; không tắt chúng.
   - Nếu Caddy trỏ vào `lms-preview` qua cổng `18088`, đặt project `lms-preview`, Compose files `/home/deploy/lms-preview-transfer/app/compose.yaml:/home/deploy/lms-preview-transfer/app/compose.web.yaml` và dùng `preview.env` hiện tại của stack làm credential `english-center-deploy-env`. Jenkins sẽ kiểm tra volume `lms-preview_postgres-data` trước khi cập nhật API/web.
5. Chờ CI push trên `main` thành công, kiểm tra quyền pull cả hai package, thử trên staging và xác minh backup PostgreSQL. **Chỉ sau khi xác nhận lần triển khai đầu tiên**, đặt `ENGLISH_CENTER_AUTO_DEPLOY=true` trong môi trường job (hoặc **Manage Jenkins → System → Global properties → Environment variables** nếu controller chỉ phục vụ production). Không đặt biến này riêng ở node. Nếu `main` đã được quét khi auto-deploy tắt, dùng **Build Now** một lần trên job con `main`. Đặt lại `false` để chặn build mới triển khai; CI vẫn chạy.

Nếu quét thấy commit trước khi CI xuất bản xong, Jenkins chờ khoảng một giờ. Nếu quá hạn hoặc GitHub/GHCR lỗi, kiểm tra CI rồi chạy lại job `main`. Nếu cần tái xuất bản, chạy lại lượt CI **push** gốc của commit hiện tại trên `main`, không dùng **Run workflow**. Manifest giữ 90 ngày; nếu artifact `release-images` đã hết hạn (giữ 3 ngày), chọn **Re-run all jobs** để tạo lại cả hai artifact. Jenkins kiểm tra lại đầu `main` ngay trước rollout, yêu cầu Compose gốc đã có API/web, chỉ cập nhật hai service này, dừng nếu PostgreSQL không healthy hoặc không gắn đúng volume, rồi kiểm tra `/api/identity/ping` qua Nginx. Có thể gián đoạn ngắn, không tự rollback vì API có thể đã chạy migration. Kiểm tra nội bộ không thay cho kiểm tra HTTPS qua Cloudflare hoặc upload R2 thật.

Smoke script cần Bash, Docker Compose, `curl`, `jq` và `openssl`. Các test `tests/scripts/*-tests.sh` dùng lệnh giả lập hoặc kiểm tra cấu hình Compose; không triển khai VPS. Xem kết quả CI tại [GitHub Actions](https://github.com/nguyenvudung365-commits/english-center/actions).

## API

| Method | Endpoint | Quyền |
|---|---|---|
| `POST` | `/api/identity/auth/login` | Không yêu cầu Bearer |
| `POST` | `/api/identity/auth/refresh` | Refresh token hợp lệ |
| `POST` | `/api/identity/auth/logout` | Bearer + refresh token thuộc người dùng (web: cookie, header `X-Session-Mode: cookie`) |
| `POST` | `/api/identity/auth/change-password` | Bearer |
| `POST` | `/api/identity/users` | `Staff` hoặc `Admin` |
| `POST` | `/api/identity/users/republish` | `Admin` |
| `POST` | `/api/academic/classes` | `Staff` hoặc `Admin` |
| `GET` | `/api/academic/classes/{id}` | `Staff` hoặc `Admin` |
| `GET` | `/api/academic/courses` | `Staff` hoặc `Admin` |
| `GET` | `/api/academic/teachers` | `Staff` hoặc `Admin` |

**Luồng sử dụng:** đăng nhập admin → lấy `accessToken` → nhập token vào **Authorize** trong Swagger → tạo tài khoản học viên/giáo viên.

```json
{
  "email": "student@example.test",
  "fullName": "Học viên",
  "password": "<mat-khau-it-nhat-8-ky-tu>",
  "role": "Student"
}
```

Endpoint tạo tài khoản chỉ nhận `Student` hoặc `Teacher`, không cấp Staff/Admin. Các role dùng chung là `Student`, `Teacher`, `Staff`, `Admin`; JWT có `sub` chứa GUID người dùng và `role` giữ nguyên tên claim.

Mật khẩu dùng PasswordHasher của ASP.NET Core Identity. Refresh token chỉ lưu dạng hash, thay mới sau mỗi lần refresh; đăng xuất thu hồi phiên gửi lên, đổi mật khẩu thu hồi toàn bộ refresh token. **Access token đã phát vẫn có hiệu lực đến khi hết hạn.** Auth endpoint giới hạn 20 yêu cầu/phút/IP; khi triển khai sau proxy cần cấu hình IP client đúng.

`POST /api/identity/users/republish` (chỉ `Admin`, body `{ "role": "Teacher" }` hoặc `{}`) phát lại `UserRegistered` cho tài khoản đã có để module khác đồng bộ; handler nhận phải idempotent theo `UserId`.

**TV1 tuần 3:** `ICurrentUser` trong BuildingBlocks cung cấp `IsAuthenticated`, `UserId`, `Role`, `IsInRole`; Host triển khai bằng HTTP context. Claim `sub` không phải GUID trả `UserId = null`, không tự tạo ID mặc định. Interface này hỗ trợ đọc danh tính, không thay thế kiểm tra role và quyền sở hữu dữ liệu trong từng module.

**Dạng lỗi API:** Host đăng ký Problem Details, exception handler và status-code pages. Dữ liệu validation sai có `errors` theo trường; các trường hợp 401/403/404/429/500 được kiểm thử theo hợp đồng lỗi, phản hồi 500 không lộ stack trace. Đây không phải cơ chế giao dịch hoặc retry liên module. Chi tiết token, claim, ma trận quyền và quy ước dữ liệu thuộc chủ sở hữu: [hợp đồng xác thực và lỗi](docs/api/hop-dong-xac-thuc-va-loi.md).

### Tạo lớp Academic

Sau khi khởi tạo cả hai schema, đăng nhập Staff/Admin và thực hiện:

1. Tạo tài khoản `Teacher` qua `/api/identity/users`. Event `UserRegistered` dựng bản sao giáo viên trong Academic. Với tài khoản đã tồn tại, Admin gọi `POST /api/identity/users/republish` với `{ "role": "Teacher" }`; body `{}` phát lại cho mọi role, kể cả admin bootstrap. Module nhận tự lọc role. Số `published` là số tài khoản đã được phát sự kiện, không bảo đảm mọi handler đã lưu thành công; bus chưa có outbox/retry bền vững.
2. Lấy `courseId` từ `/api/academic/courses` và `teacherId` từ `/api/academic/teachers`.
3. Gọi `POST /api/academic/classes` với payload:

```json
{
  "code": "IELTS-2026-01",
  "name": "IELTS Foundation K1",
  "courseId": "<guid-khoa-hoc>",
  "classType": "Main",
  "startDate": "2026-11-02",
  "endDate": "2027-01-30",
  "maxStudents": 20,
  "tuitionFee": 4500000,
  "teacherId": "<guid-giao-vien>"
}
```

`classType` nhận `Main` hoặc `Supplementary`. Mã lớp được chuẩn hóa và phải duy nhất; ngày kết thúc sau ngày bắt đầu, sĩ số lớn hơn 0, học phí là số nguyên VND từ 0 đến 999.999.999.999. Tạo thành công trả 201 cùng địa chỉ đọc lại và phát `ClassCreated`. Trạng thái lớp suy ra từ ngày theo giờ Việt Nam (UTC+7).

**Đồng bộ lớp cũ sang Enrollment (TV3 tuần 3):** Staff/Admin gọi `POST /api/academic/classes/republish` (không body, 200 với `{ "published": N }`) để phát lại toàn bộ lớp, hoặc `POST /api/academic/classes/{id}/replay` (không body, 202; lớp không tồn tại trả 404) để phát lại một lớp. Chưa đăng nhập trả 401, Student/Teacher trả 403. Academic chỉ đọc schema của mình và phát `ClassCreated`; Enrollment dựng snapshot theo `ClassId`, không tạo trùng và không đặt lại sĩ số đang có. Phản hồi chỉ xác nhận phát sự kiện, cần kiểm tra luồng ghi danh/hóa đơn và log handler để xác nhận đồng bộ.

### Ghi danh và quyền truy cập bài tập

`/api/enrollment/enrollments` là luồng ghi danh có kiểm tra sĩ số, học phí, giới hạn vi phạm và phát sự kiện tạo hóa đơn. `/api/enrollment/memberships` chỉ cấp/thu hồi quyền bài tập trên ghi danh còn hiệu lực đã có; không tự tạo ghi danh, hóa đơn hoặc thay đổi sĩ số. Thu hồi quyền bài tập không hủy ghi danh hay hóa đơn.

Migration `UnifyEnrollmentMembership` hợp nhất quyền bài tập cũ vào bản ghi ghi danh. Sao lưu database trước khi cập nhật. Nếu có dữ liệu `class_enrollments` chưa có ghi danh tương ứng, migration chủ động dừng và giữ dữ liệu: cần giáo vụ đối soát, tạo ghi danh bằng luồng nghiệp vụ với học phí/giới hạn đã duyệt, kiểm tra sĩ số và phát lại sự kiện còn thiếu trước khi chạy lại. Không tự biến quyền bài tập cũ thành nghĩa vụ học phí. Migration này không hỗ trợ rollback tự động; khôi phục bản sao lưu nếu cần trở về trước khi hợp nhất.

## Kiểm thử

```bash
dotnet test EnglishCenter.sln -c Release
```

Frontend (từ thư mục gốc):

```bash
cd frontend
npm ci
npm test
npm run build
```

- **GitHub Actions:** [CI của commit `cbee4e2` trên `main`](https://github.com/nguyenvudung365-commits/english-center/actions/runs/49079815841) đã qua kiểm thử backend, kiểm tra Docker Compose với PostgreSQL/MinIO, **765/765 test frontend** và build giao diện.
- **Web demo:** Đã kiểm tra riêng trên tên miền thật: đăng nhập bằng cả bốn vai trò, xem hồ sơ và ảnh đại diện, Giáo viên tải PDF bài nộp, Học viên mở bài đã công bố và tải PDF bài nộp của mình. Sau khi nạp dữ liệu demo ngày 06/12/2026, đã đối chiếu nội dung **88 PDF và 4 ảnh đại diện** trong R2.

| Bộ kiểm thử | Phạm vi |
|---|---|
| ArchitectureTests | Ranh giới module, dependency và ProjectReference |
| BuildingBlocks.Tests | Event Bus, DI scope và hành vi xử lý handler |
| Academic.Tests | Domain/Application tạo lớp, validation và handler đồng bộ giáo viên |
| IntegrationTests | Host, ping, schema, Identity/Academic qua HTTP; Media validation/quyền sở hữu/immutable file; chống ghi nhận trùng EnrollmentId trong recorder Finance |

Auth test dùng SQLite trong bộ nhớ và không yêu cầu PostgreSQL ngoài. Kiểm tra SQL migration không thay thế việc chạy migration, constraint và luồng nghiệp vụ trên PostgreSQL thật.

Kiểm chứng PostgreSQL: đặt biến môi trường `ENGLISHCENTER_TEST_POSTGRES` là chuỗi kết nối tới server PostgreSQL có quyền tạo database; test tự tạo database tạm và xóa khi xong. Chạy bằng:

```bash
dotnet test tests/EnglishCenter.IntegrationTests --filter "FullyQualifiedName~IdentityPostgresTests|FullyQualifiedName~MediaFilePostgresTests"
```

Để chạy tự động trên PostgreSQL 17 cô lập (Bash, Docker daemon đang chạy, .NET 10 và OpenSSL):

```bash
bash tests/scripts/ci-postgres-tests.sh  # Kiểm tra runner bằng mock, không chạy database thật
bash scripts/ci-postgres.sh             # Chạy 4 Identity + 2 Media trên PostgreSQL thật
```

Runner sinh mật khẩu riêng, mở cổng PostgreSQL ngẫu nhiên chỉ trên loopback, chờ database sẵn sàng rồi chạy bộ test Identity và Media (migration riêng, CAS revision đồng thời, chặn owner khác). Runner yêu cầu TRX có ít nhất 6 test đã chạy, tất cả đạt và không bỏ qua; lỗi test, thiếu báo cáo hoặc database không sẵn sàng đều làm bước CI thất bại. Container và volume tạm được dọn sau khi chạy; không sử dụng database hay credential triển khai. Báo cáo thật được lưu dưới `TestResults/Postgres/<run-id>/`. Mock chạy trong thư mục tạm riêng, không tạo bằng chứng PostgreSQL giả trong `TestResults`.

GitHub Actions có bước **Identity và Media trên PostgreSQL thật** riêng bên cạnh test thường và smoke Compose. Không đặt `ENGLISHCENTER_TEST_POSTGRES` trỏ vào database nghiệp vụ; dùng server kiểm thử riêng vì test tạo/xóa database tạm.

## Đóng góp

```text
main                         Bản ổn định
└── develop                  Nhánh tích hợp
    └── feature/<cong-viec>   Nhánh tính năng, mở PR vào develop
```

1. Tạo nhánh từ `develop` đã cập nhật; thống nhất contract trước khi thay đổi giao tiếp liên module.
2. Triển khai trong phạm vi được giao, bổ sung kiểm thử phù hợp và chạy toàn bộ test.
3. Mở Pull Request vào `develop`, mô tả thay đổi, cách kiểm tra và giới hạn còn lại bằng tiếng Việt.
4. Nhờ thành viên khác review và kiểm tra CI trước khi merge. Mọi thay đổi vào `main`, kể cả sửa nhanh hoặc cập nhật README, đi qua **Pull Request**, không push trực tiếp.

## Nhóm phát triển

| Thành viên | Phụ trách |
|---|---|
| Nguyễn Vũ Dũng | Identity, BuildingBlocks, xác thực và tích hợp các module. Chủ trì frontend React (FE-01 đến FE-06), tổng quan quản trị, hồ sơ học viên và tra cứu học phí. Phụ trách MediaNotification, lưu trữ MinIO/R2, thông báo, phản hồi, Docker Compose, GitHub Actions, GHCR, Jenkins và triển khai VPS. Phát triển **Luyện tập AI**: giao diện, API Academic, dịch vụ FastAPI, thử nghiệm GEC-T5 và WavLM trên Kaggle, đóng gói dịch vụ suy luận ([#46](https://github.com/nguyenvudung365-commits/english-center/pull/46), [#47](https://github.com/nguyenvudung365-commits/english-center/pull/47)). |
| Lê Đỗ Việt Tùng | Academic: quản lý khóa học, lớp, lịch, điểm danh, tài liệu, giao bài, nộp bài và chấm điểm. Phối hợp tích hợp giao diện học tập. |
| Nguyễn Hồng Lịch | Enrollment và Finance: ghi danh, kiểm tra đầu vào, cảnh báo, tự động tạo hóa đơn, thanh toán và kiểm thử tích hợp ([#9](https://github.com/nguyenvudung365-commits/english-center/pull/9), [#16](https://github.com/nguyenvudung365-commits/english-center/pull/16)). |
| Nguyễn Lý Tiền | Đóng góp cấu hình Docker và CI/CD ban đầu qua [PR #6](https://github.com/nguyenvudung365-commits/english-center/pull/6). |

**Nhóm 8 · Môn 608819 · Phát triển ứng dụng phía máy chủ nâng cao**

Mã nguồn được quản lý tại repository này. Tài liệu báo cáo và phân công chi tiết lưu riêng trên Google Drive của nhóm.

## Lưu tệp qua MediaNotification

Luồng tệp cá nhân dùng Bearer và kiểm tra chủ sở hữu: `POST /api/media-notification/files/presign`, `POST /api/media-notification/files/{fileId}/confirm`, `GET /api/media-notification/files/{fileId}/download`. Tài liệu lớp, đề thi và bài nộp có kiểm tra quyền riêng; xem [hợp đồng bài tập, chấm điểm và luyện tập](docs/api/tv2-bai-tap-cham-diem-luyen-tap.md).

Compose gốc bật migration Identity, Academic **và MediaNotification**, mặc định kết nối R2 theo `.env.example`; bucket private và CORS phải cấu hình trên Cloudflare. MinIO chỉ còn trong `compose.minio.yaml` cho local/test: init client build từ commit upstream được pin, tạo bucket private và policy theo prefix; API không dùng root MinIO. Không tự nhận upload R2 đã chạy đạt chỉ vì Compose config hợp lệ hoặc container healthy.

Kiểm tra định dạng **không phải quét malware**. Ai có URL đã ký có thể dùng URL đó trong thời hạn hiệu lực; không đưa URL vào log hoặc tài liệu công khai.

**Giới hạn khi đưa vào sử dụng với người dùng thật:** giới hạn 20 MiB được kiểm tra khi xác nhận, chưa giới hạn dung lượng PUT vào `staging/`. Cần giới hạn upload ở tầng storage/proxy, quota và số ticket theo người dùng, giới hạn số confirm đồng thời, cùng lifecycle chỉ cho `staging/`. Chưa có tác vụ tự dọn tệp rác; không đặt hạn xóa cho toàn bộ `files/` vì có tệp đang được ứng dụng tham chiếu.
