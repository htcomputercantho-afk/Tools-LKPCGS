# Changelog

Tất cả các thay đổi nổi bật của **Tools LKPCGS (Linh Kiện PC Giá Sỉ Windows Installer)** được ghi nhận tại đây.

## [0.1.17] - 2026-12-31
- Them-Vao-Menu-Anhdv.cmd khi chay tu o cung may tinh se tu dong chep Tools-LKPCGS-PE.exe (va Tools-LKPCGS.exe neu co) sang phan vung DATA\MyTools\ cua USB Boot, dong thoi quet moi thu muc cap 1 trong WinPE.

## [0.1.16] - 2026-12-31
- Bo tich hop Menu Anhdv (Them-Vao-Menu-Anhdv.cmd) tu dong nhan dien bat ky ten thu muc nao ban dat Tools-LKPCGS-PE.exe (khong bat buoc ten MyTools\).

## [0.1.15] - 2026-12-31
- Dong goi bo tich hop Menu Apps Anhdv Boot an toan (Tools-LKPCGS-Anhdv-Menu.zip) len GitHub Releases kem tinh nang tu dong cap nhat khi chay Them-Vao-Menu-Anhdv.cmd (khong sua file WIM).

## [0.1.14] - 2026-12-31
- Tu dong kiem tra cap nhat ngam khi mo Tools-LKPCGS-PE.exe (im lang neu chua co mang hoac da la ban moi nhat; hien hop thoai kieu moi neu co ban cap nhat).
- Go bo bo script sua file WIM khoi repo va workflow phat hanh de tranh lam hong kiem tra toan ven cua Anhdv Boot Premium.

## [0.1.13] - 2026-12-30
- Doc va mount file .iso khong can PowerShell (tu dong dung ImDisk trong Anhdv Boot WinPE, fallback sang 7-Zip), ho tro update online bang cmd.exe trong WinPE.
- Sua loi kiem tra phan cung Windows 11 (TPM 2.0 & Secure Boot) trong WinPE bang tbs.dll + ACPI Registry + bien UEFI (dung chung cho ca app Windows & app WinPE).
- Khac phuc triet de loi treo man hinh "It's taking a bit longer than expected" khi cai Win 10/11 khong cam mang (tach RunOnce chay nen doc lap & tat FirstLogonAnimation).
- Nhung wimlib-imagex 1.14.5 (610 KB) tang toc bung anh WIM/ESD ngang WinNTSetup va hien % tien trinh real-time (tu fallback DISM neu can).
- Nang cap giao dien Tools-LKPCGS-PE.exe: thanh ProgressBar %, nhat ky to mau phan cap (Xanh duong / Xanh la / Vang / Do) va hop thoai thong bao thiet ke rieng thay MessageBox mac dinh.
- Dong goi bo script 1-click Tools-LKPCGS-Anhdv-Shortcut.zip (tu mo/an phan vung Boot an, chen shortcut Desktop Anhdv Boot & tu update qua GitHub).

## [0.1.12] - 2026-12-30
- Gop Buoc 2 & 3 tren trang Cai dat Windows thanh giao dien chia o truc quan kieu MiniTool Partition Wizard (thanh ty le dung luong that, o chon tich Xoa/Giu, chip Do/Xanh la o Tom tat, Expander Office/Unattend tu bung khi tich).
- Tu dong dat nhan o C: thanh WIN-10 hoac WIN-11 theo phien ban Windows cai dat.
- Ra mat ung dung Tools-LKPCGS-PE.exe (WPF gon nhe chay truc tiep tren Anhdv Boot WinPE & Safe Mode) kem tai ISO tu Google Drive, nut Huy tai, sua Boot, SFC, Sao luu/Nap Driver, don rac khan cap, BitLocker va tu dong Update Online.
- Cap nhat GitHub Actions dong goi va phat hanh dong thoi ca Tools-LKPCGS.exe va Tools-LKPCGS-PE.exe.

## [0.1.11] - 2026-12-27
- Tich hop tinh nang Bypass kiem tra phan cung Windows 11 (TPM 2.0, Secure Boot, RAM, CPU) vao offline SYSTEM hive; tu dong kiem tra phan cung de tu dong tich/bo tich.
- Bo tu dong tich mac dinh muc sao luu & phuc hoi Driver khi cai Windows moi.
- Chuan hoa mau sac thong bao toan he thong (Xanh duong: thong tin, Xanh la: hoan thanh, Vang: canh bao, Do: loi/can xu ly).
- Sua loi don app rac tren Windows 10 phai chay 2 lan moi xoa het.
- Bo sung tinh nang Toi uu Service chay nen khong can thiet vao tinh chinh sau cai Win va menu Tien ich (kem nut Khoi phuc mac dinh).

## [0.1.10] - 2026-12-27
- Khac phuc triet de loi cat chu va de chu khi thu nho cua so o cac trang Cai dat Windows, Cai ung dung, Don app rac, Dashboard va Cai dat (chia cot Grid * / Auto va bat TextWrapping).

## [0.1.9] - 2026-12-26
- Sua loi vong lap cho ket noi Internet (Test-InternetReady) sau khi cai Windows moi; nhan Enter sau khi co mang se tu dong tiep tuc cai dat app.
- Tu dong cau hinh chuan cho UniKey va EVKey (ho tro x86/x64/ARM64) va tu khoi chay ngay sau khi cai dat.
- Tu dong tich hop ban quyen WinRAR (rarreg.key) ngay sau khi cai dat.
- Doi ten nut cai dat thanh "Bat dau cai dat Windows", them icon ung dung va liet ke ten cac app duoc chon trong hop thoai xac nhan.

## [0.1.8] - 2026-12-26
- Thêm chốt chặn an toàn & chú thích lý do không cho bật Làm sạch toàn bộ ổ đĩa khi bộ cài tạm buộc phải nằm trên chính ổ đĩa đích.
- Tự động kiểm tra kết nối WiFi/Internet sau khi cài Windows mới; tạm dừng mở bảng chọn WiFi chờ kết nối mạng hoặc cài driver WiFi rồi mới cài app & Office.
- Bổ sung mục bật .NET Framework 3.5 (tự kiểm tra trạng thái Đã bật sẵn) và 4 gói thư viện hệ thống (VC++ 2015-2022 x64/x86, .NET Desktop Runtime 8, DirectX) vào Cài ứng dụng cơ bản.
- Thiết lập mặc định Icon Desktop cỡ nhỏ (Small icons - 32px) trong bộ tinh chỉnh sau cài Windows.

## [0.1.7] - 2026-12-23
- Sửa lỗi quyền UnauthorizedAccessException trên khóa TaskbarDa (Windows 11) khi chạy tinh chỉnh sau cài Windows.
- Bổ sung gỡ bỏ app rác Microsoft Family Safety vào danh sách Debloat.
- Khắc phục triệt để 3 mục tinh chỉnh: bỏ tích Animate windows when minimizing and maximizing, bật đúng Preview pane trong File Explorer và sửa lỗi khung dưới Control Panel bị phóng to.

## [0.1.6] - 2026-12-23
- Nâng cấp bộ tải cập nhật Online sang 4 luồng song song (HTTP Range) giúp tải nhanh hơn và không bị treo giữa chừng.
- Tự động phát hiện nghẽn mạng sau 15 giây để nối lại đúng vị trí đang tải, không cần tải lại từ đầu.
- Hiển thị dung lượng đã tải (MB/MB), tốc độ tải trực tiếp (MB/s) và cho phép bấm Hủy tải bất cứ lúc nào.

## [0.1.5] - 2026-12-23
- Bo sung day du 10 tep dich vu (.exe) cua bo driver Intel RST/VMD vao kho Git (.gitignore) de khac phuc loi dism.exe ExitCode=2 khi tich hop driver vao WinPE.
- Dong bo dung luong ban build tren GitHub Actions giong 100% ban build local (~134 MB).

## [0.1.4] - 2026-12-23
- Them cua so bao doi va thanh tien trinh trong luc thay the tep va tu khoi dong lai sau khi cap nhat online.

## [0.1.3] - 2026-12-23
- Bo sung buoc build va nhung LinhKienPCGiaSi.WinPE.Engine.exe vao ban phat hanh tren GitHub Actions (khac phuc loi thieu WinPE Engine khi cai Windows).

## [0.1.2] - 2026-12-22
- Sua loi khong mo duoc file tai tu GitHub Releases do ten file co dau cach bi doi thanh dau cham (Tools-LKPCGS.exe).

## [0.1.1] - 2026-12-22
- Tu dong kiem tra va bat bang thong bao cap nhat ngay ngoai man hinh dang nhap khi mo app.
- Thiet ke bang thong bao cap nhat voi thong tin phien ban, changelog va thanh tien trinh tai truc tiep.
- An cau hinh GitHub thu cong trong Cai dat, tu dong dong bo nguon cap nhat cho toan bo ky thuat vien.
- Sua loi CsWinRT1032 khi build tren GitHub Actions va tu dong don file build local sau khi dong goi.

## [0.1.0] - 2026-12-22
- Ra mắt bộ công cụ triển khai Windows tự động qua WinPE (hỗ trợ cả UEFI & Legacy MBR).
- Tích hợp cài đặt ứng dụng cơ bản (Zalo, Chrome, UniKey, EVKey, UltraViewer, TeamViewer, Office...) & dọn app rác/quảng cáo chạy nền.
- Bổ sung menu Tiện ích: kiểm tra & tắt BitLocker, tắt Windows Update (giữ Microsoft Store), tắt/bật Windows Defender.
- Theo dõi phần cứng thời gian thực (CPU %, xung nhịp GHz, RAM, dung lượng & sức khỏe ổ cứng).
- Hỗ trợ kiểm tra và cập nhật phiên bản mới trực tuyến qua GitHub Releases.
