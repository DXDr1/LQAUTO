LQAUTO - Windows Graphics Capture build

Bản này đổi backend đọc FiveM sang Windows Graphics Capture (WGC), giống hướng Window Capture/app capture của Discord/OBS.

Điểm quan trọng:
- Không dùng PrintWindow.
- Không dùng GetDC/BitBlt lên window FiveM.
- Không dùng CopyFromScreen khi đang ở mode FiveM.
- Capture session được mở 1 lần và cache frame mới nhất cho các module dùng chung.
- Nếu chọn Desktop mode thì app vẫn dùng CopyFromScreen như bản gốc.

Yêu cầu:
- Windows 10 1903 trở lên, khuyến nghị Windows 10/11 mới.
- Project target: net10.0-windows10.0.19041.0.

Nếu build báo thiếu Windows.Graphics.*:
- Chạy dotnet restore trước.
- Đảm bảo Windows SDK đã cài trong Visual Studio Installer.
