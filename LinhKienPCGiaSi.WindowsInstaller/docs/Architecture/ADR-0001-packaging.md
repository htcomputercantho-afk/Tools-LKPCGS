# ADR-0001: Kiểu đóng gói — Unpackaged (self-contained Windows App SDK)

- Trạng thái: Đề xuất (chờ người phụ trách kiến trúc nghiệm thu)
- Phạm vi: Phase 1A

## Bối cảnh
Ứng dụng là tiện ích Windows dùng chung, sau này cần thao tác hệ thống (đĩa, DISM, WinPE, USB) và có thể cần
thành phần chạy quyền Administrator. Có thể phải chạy từ USB hoặc trong môi trường kỹ thuật viên.

## So sánh

| Tiêu chí | MSIX (packaged) | Unpackaged |
|---|---|---|
| Cài/gỡ, cập nhật tự động | Tốt (App Installer, rollback sạch) | Tự làm (installer/portable) |
| Chạy portable / từ USB | Không | Có |
| Quyền Administrator | Hạn chế: `requireAdministrator` không được hỗ trợ tốt cho app packaged thông thường; cần `allowElevation` capability (restricted) hoặc helper riêng | Manifest `requireAdministrator`/UAC bình thường |
| Truy cập hệ thống tệp / registry | Virtualization, container hóa một phần | Không hạn chế |
| Ký số | Bắt buộc (chứng chỉ tin cậy) | Khuyến nghị, không bắt buộc để chạy |
| Chạy trong WinPE | Không | **Không áp dụng cho ứng dụng WinUI 3** (xem mục WinPE bên dưới) |
| Phụ thuộc Windows App SDK runtime | Qua framework package | Self-contained: đóng kèm, không cần cài |

## Quyết định
Dùng **Unpackaged** (`WindowsPackageType=None`) với **`WindowsAppSDKSelfContained=true`**.

Lý do: nhu cầu quyền Administrator, thao tác đĩa/hệ thống không bị virtualization, khả năng chạy portable/từ USB
trên Windows đầy đủ, và không yêu cầu cài runtime trên máy khách.

## WinPE Deployment Engine là môi trường riêng

**Không giả định ứng dụng WinUI 3 này chạy được trong WinPE.** WinPE là hệ điều hành tối giản, thiếu nhiều thành phần mà
WinUI 3 / Windows App SDK / XAML / DirectComposition phụ thuộc (shell, dịch vụ, một số API đồ họa và gói ứng dụng).
Chưa có xác nhận hay thử nghiệm nào ở Phase 1A, nên chưa được coi là khả thi.

Kiến trúc định hướng:
- **App WinUI 3** (dự án này) chỉ chạy trên Windows đầy đủ (Windows 10 1809+/11).
- **WinPE Deployment Engine** là một **môi trường/thành phần riêng**, sẽ được thiết kế và kiểm chứng độc lập ở phase sau
  (ví dụ engine không dùng WinUI, chạy bằng console/headless hoặc UI tối giản phù hợp WinPE).
- Hai bên giao tiếp qua hợp đồng (interface/dữ liệu cấu hình) trong Core, không dùng chung tầng UI.
- Core nên giữ thuần BCL để có thể tái sử dụng cho engine WinPE nếu khả thi, nhưng việc này **chưa được cam kết**.

Phase 1A không triển khai WinPE, không tạo WinPE và không thay đổi kiến trúc bốn project hiện có.

## Hệ quả
- Manifest hiện là `asInvoker`. Chiến lược nâng quyền (tách helper elevated, hoặc manifest riêng) quyết định ở phase sau;
  **không triển khai Windows Service / privileged helper ở Phase 1A.**
- Cần tự xây installer/cập nhật (có thể thêm sau; MSIX vẫn có thể bổ sung như kênh phân phối thứ hai).
- Dung lượng lớn hơn do đóng kèm runtime.
- Nên ký số các tệp thực thi trước khi phát hành để tránh SmartScreen.
