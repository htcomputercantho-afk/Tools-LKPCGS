# Hướng dẫn phát triển

## Yêu cầu
- .NET SDK 10.x (đã kiểm tra: 10.0.401).
- Windows 10 1809+ / Windows 11, x64. Windows App SDK được đóng kèm (self-contained), không cần cài riêng.
- Visual Studio 2026 (hoặc 2022 17.14+) với workload ".NET desktop" để mở solution; build CLI không bắt buộc VS.

## Lệnh
```powershell
dotnet restore
dotnet build -c Debug
dotnet test src/LinhKienPCGiaSi.WindowsInstaller.Tests
dotnet run --project src/LinhKienPCGiaSi.WindowsInstaller.App
# Mở Design System Preview (chỉ dùng nội bộ khi phát triển, không ảnh hưởng MainWindow)
dotnet run --project src/LinhKienPCGiaSi.WindowsInstaller.App -- --design-system-preview
```

## Quy ước
- Chỉ dùng package stable; phiên bản khai báo trong `Directory.Packages.props`.
- Cảnh báo bị coi là lỗi (`TreatWarningsAsErrors`).
- Unit test không được chạm ổ đĩa thật.
