# Kiến trúc tổng quan

```text
App  ──►  Core  ◄──  Infrastructure
 │                        ▲
 └──── (DI composition) ──┘          Tests ──► Core, Infrastructure
```

| Project | Vai trò | Được phép phụ thuộc |
|---|---|---|
| App | WinUI 3, Views, ViewModels, Navigation, composition root (DI) | Core, Infrastructure (chỉ để đăng ký DI) |
| Core | Models, Interfaces, Enums, business rules | Không có (BCL thuần) |
| Infrastructure | Triển khai interface của Core: Windows, phần cứng, log | Core |
| Tests | xUnit | Core, Infrastructure |

Quy tắc: Core không tham chiếu WinUI/WMI/PowerShell; Infrastructure không tham chiếu App;
ViewModel không chạy DiskPart/DISM/PowerShell. Quy tắc được kiểm bằng `CoreDependencyTests`.

## Điều chỉnh so với đặc tả
- Thư mục `Infrastructure/System` dùng namespace `...Infrastructure.WindowsSystem` để tránh xung đột với namespace `System` của .NET.
- Infrastructure/Tests target `net10.0-windows` (sẽ dùng API Windows); Core là `net10.0` thuần.
- `Core/Services`, `Infrastructure/Storage`, `Infrastructure/Diagnostics`, `App/Controls|Converters|Styles|Services` giữ chỗ bằng `.gitkeep` (Phase 1B+); `App/Services` hiện chỉ có `IUiDispatcher`.
- Quản lý phiên bản package tập trung (`Directory.Packages.props`).

## Đã có ở Phase 1A
- Hosting + DI (`App.xaml.cs` → `ConfigureServices`, `AddInfrastructure()`).
- MVVM với CommunityToolkit.Mvvm; ViewModel dùng constructor injection.
- `IHardwareService` (CPU/RAM/máy/BIOS đọc-chỉ từ registry & API; **chưa liệt kê đĩa**), `ISystemStatusService`.
- Logging: `Microsoft.Extensions.Logging` → `InMemoryLoggerProvider` → `ILogStore` (hiển thị ở trang Logs).

Xem thêm: [ADR-0001 Packaging](ADR-0001-packaging.md).
