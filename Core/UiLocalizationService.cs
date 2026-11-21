using System;
using System.Collections.Generic;
using System.Text;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace LQAUTO.Core;

public static class UiLocalizationService
{
    private const string WatchClass = "lq-localization-watch";
    private static bool _isTranslating;

    private static readonly Dictionary<string, string> VieToEng = new(StringComparer.Ordinal)
    {
        ["Sáng"] = "Light",
        ["Tối"] = "Dark",
        ["Tự động"] = "Auto",
        ["SÁNG"] = "LIGHT",
        ["TỐI"] = "DARK",
        ["TỰ ĐỘNG"] = "AUTO",
        ["Tiếng Anh"] = "English",
        ["Tiếng Việt"] = "Vietnamese",
        ["// MODULE"] = "// MODULES",
        ["// GIAO DIỆN"] = "// DISPLAY MODE",
        ["// BẢNG ĐIỀU KHIỂN MODULE"] = "// ACTIVE MODULE PANEL",
        ["TRẠNG THÁI HỆ THỐNG : SẴN SÀNG"] = "SYSTEM STATUS : READY",
        ["MÁY ĐÃ XÁC THỰC"] = "SECURE NODE",
        ["BẢNG ĐIỀU KHIỂN LQAUTO"] = "TACTICAL CONTROL SYSTEM",
        ["CHẾ ĐỘ MÀU"] = "THEME",
        ["NGÔN NGỮ"] = "LANGUAGE",
        ["CORE"] = "CORE",
        ["TRANG CHÍNH"] = "SYSTEM CORE",
        ["PHÍM TẮT / GÁN PHÍM"] = "HOTKEY / REGISTER KEY",
        ["CHƯA GÁN"] = "UNASSIGNED",
        ["NHẤN PHÍM..."] = "PRESS KEY...",
        ["ĐANG GHI"] = "RECORDING",
        ["GHI PHÍM"] = "RECORD",
        ["PHÍM KHÔNG HỖ TRỢ"] = "UNSUPPORTED KEY",
        ["BẬT PHÍM TẮT"] = "ENABLE HOTKEY",
        ["ĐANG BẬT"] = "ONLINE",
        ["ĐANG TẮT"] = "OFFLINE",
        ["TOÀN MÀN HÌNH"] = "DESKTOP",
        ["ĐÃ KHỚP"] = "MATCH",
        ["CHƯA KHỚP"] = "UNMATCH",
        ["BẬT"] = "ON",
        ["TẮT"] = "OFF",
        ["BẬT | Đang chạy"] = "ON | Running",
        ["TẮT | Chờ"] = "OFF | Idle",
        ["TẮT | Chưa chọn vùng UI"] = "OFF | UI region not selected",
        ["TẮT | Chưa chọn vùng chữ rơi"] = "OFF | Falling-text region not selected",
        ["TẮT | Chưa chọn vùng ô nhập"] = "OFF | Input region not selected",
        ["Chờ"] = "Idle",
        ["Đang chạy"] = "Running",
        ["Sẵn sàng"] = "Ready",
        ["Chưa chạy"] = "Not running",
        ["LƯU"] = "SAVE",
        ["ÁP DỤNG"] = "APPLY",
        ["CHỌN"] = "SELECT",
        ["XEM"] = "VIEW",
        ["XÓA DATA"] = "DELETE DATA",
        ["LÀM MỚI"] = "REFRESH",
        ["Đặt lại toàn bộ"] = "Reset all",
        ["RESET LỆCH TÂM"] = "RESET OFFSET",
        ["Preview"] = "Preview",
        ["Kiểu tâm"] = "Crosshair style",
        ["Màu sắc"] = "Color",
        ["Kích thước & hiển thị"] = "Size & display",
        ["Kích thước"] = "Size",
        ["Độ dày"] = "Thickness",
        ["Khoảng hở"] = "Gap",
        ["Kích thước chấm"] = "Dot size",
        ["Độ trong suốt"] = "Opacity",
        ["Lệch tâm"] = "Offset",
        ["Ngang X"] = "Horizontal X",
        ["Dọc Y"] = "Vertical Y",
        ["Tuỳ chọn"] = "Options",
        ["Hiện chấm giữa"] = "Show center dot",
        ["Hiệu ứng phát sáng"] = "Glow effect",
        ["Ẩn khỏi ghi hình"] = "Hide from capture",
        ["TÂM ẢO"] = "CROSSHAIR",
        ["MÁY TÍNH"] = "TYPING GAME",
        ["CÂU CÁ"] = "FISHING",
        ["CẢNH BÁO"] = "ALERTS",
        ["RỬA ĐÁ"] = "WASHING",
        ["OVERLAY"] = "OVERLAY",
        ["ĐỒNG HỒ"] = "CLOCK",
        ["HUD"] = "HUD",
        ["Từ cuối: -"] = "Last word: -",
        ["Vùng UI / job"] = "UI / job region",
        ["Chưa chọn vùng UI"] = "UI region not selected",
        ["Vùng chữ rơi"] = "Falling-text region",
        ["Chưa chọn vùng chữ rơi"] = "Falling-text region not selected",
        ["Vùng ô nhập"] = "Input region",
        ["Chưa chọn vùng ô nhập"] = "Input region not selected",
        ["OCR ngoại tuyến"] = "Offline OCR",
        ["Chu kỳ quét (ms)"] = "Scan interval (ms)",
        ["Độ phóng OCR 1-5"] = "OCR scale 1-5",
        ["Độ tin cậy tối thiểu 0-100"] = "Minimum confidence 0-100",
        ["Độ trễ click tối thiểu/tối đa (ms)"] = "Min/max click delay (ms)",
        ["Độ trễ gõ tối thiểu/tối đa (ms)"] = "Min/max typing delay (ms)",
        ["Overlay highlight được quản lý trong module OVERLAY"] = "Highlight overlay is managed in the OVERLAY module",
        ["Vùng nhận diện"] = "Detection region",
        ["Chưa chọn vùng"] = "Region not selected",
        ["CHỌN VÙNG"] = "SELECT REGION",
        ["TỰ NHẬN VÙNG"] = "AUTO RECORD",
        ["XEM VÙNG"] = "VIEW REGION",
        ["Phím và cấu hình"] = "Keys and settings",
        ["Phím cuối"] = "Final key",
        ["Chu kỳ quét"] = "Scan interval",
        ["Hotkey"] = "Hotkey",
        ["Thông số nhận diện"] = "Detection settings",
        ["Độ khớp (%)"] = "Match (%)",
        ["Trễ phát hiện (ms)"] = "Detect delay (ms)",
        ["Trễ phím (ms)"] = "Key delay (ms)",
        ["Trễ sau cùng (ms)"] = "Final delay (ms)",
        ["Tự động ăn và uống"] = "Automatic eating and drinking",
        ["TỰ ĐỘNG ĂN"] = "AUTO EAT",
        ["Phím ăn"] = "Eat key",
        ["TỰ ĐỘNG UỐNG"] = "AUTO DRINK",
        ["Phím uống"] = "Drink key",
        ["Ngưỡng ăn (%)"] = "Eat threshold (%)",
        ["Ngưỡng uống (%)"] = "Drink threshold (%)",
        ["TỰ BẤM"] = "AUTO PRESS",
        ["Phím"] = "Key",
        ["Chờ sau khi ăn/uống (ms)"] = "Wait after eating/drinking (ms)",
        ["Kiểm tra quăng mồi [E]"] = "Verify recast [E]",
        ["Chưa chọn vùng OCR [E]"] = "OCR [E] region not selected",
        ["Âm báo thất bại"] = "Failure alert sound",
        ["FIX HUD"] = "FIX HUD",
        ["Detect màu fill HUD trước nếu server đổi màu, sau đó chọn điểm/FIX HUD. Chọn tay tối thiểu 3 ô HUD bất kỳ, sau đó bấm FIX HUD để ép 7 ô cùng kích cỡ, thẳng hàng và đúng khoảng cách. Thứ tự: máu - giáp - thức ăn - nước - oxy - stress - sức khoẻ."] =
            "Detect the HUD fill color first if the server changes color, then pick points or use FIX HUD. Select at least 3 HUD boxes manually, then press FIX HUD to align all 7 boxes with equal size and spacing. Order: health - armor - food - water - oxygen - stress - body health.",
        ["DETECT MÀU"] = "DETECT COLOR",
        ["Máu"] = "Health",
        ["Giáp"] = "Armor",
        ["Đồ ăn"] = "Food",
        ["Nước"] = "Water",
        ["Oxy"] = "Oxygen",
        ["Sức khoẻ"] = "Body health",
        ["Stress"] = "Stress",
        ["Chưa chọn"] = "Not selected",
        ["BẬT CẢNH BÁO"] = "ENABLE ALERT",
        ["CHỌN ĐIỂM"] = "PICK POINT",
        ["TEST ÂM"] = "TEST SOUND",
        ["TEST CẢNH BÁO"] = "TEST ALERT",
        ["Âm thanh và overlay"] = "Sound and overlay",
        ["Âm lượng cảnh báo"] = "Alert volume",
        ["Thiết bị âm thanh"] = "Audio device",
        ["Cỡ chữ tag %"] = "Percent tag font size",
        ["Preset pulse cảnh báo"] = "Alert pulse preset",
        ["Lap am canh bao"] = "Alert repeat",
        ["1 lan"] = "1 time",
        ["2 lan"] = "2 times",
        ["3 lan"] = "3 times",
        ["4 lan"] = "4 times",
        ["5 lan"] = "5 times",
        ["PHÍM TẮT BẬT/TẮT"] = "ON/OFF HOTKEY",
        ["PHÍM TẮT TOÀN CỤC"] = "GLOBAL TOGGLE KEYBIND",
        ["PHÍM HIỆN TẠI"] = "CURRENT KEY",
        ["SẴN SÀNG"] = "READY",
        ["KEY"] = "KEY",
        ["CHẾ ĐỘ GHI PHÍM"] = "RECORD MODE",
        ["Bấm GHI PHÍM rồi nhấn phím hoặc cụm phím muốn dùng."] = "Press RECORD, then press the key or key combo you want to use.",
        ["TỰ BẤM E"] = "AUTO E",
        ["TỰ ĐỔI KHOẢNG CHỜ"] = "RANDOMIZED INTERVAL ENGINE",
        ["CHỜ TỐI THIỂU"] = "MIN DELAY",
        ["CHỜ TỐI ĐA"] = "MAX DELAY",
        ["Đơn vị: giây • Tool sẽ random delay sau mỗi lần bấm E"] = "Unit: seconds - the tool randomizes delay after each E press",
        ["OVERLAY TRONG GAME"] = "GAME OVERLAY",
        ["Countdown overlay được quản lý trong module OVERLAY"] = "Countdown overlay is managed in the OVERLAY module",
        ["ÂM BÁO KHI DỪNG"] = "STOP SOUND EFFECT",
        ["Âm thanh phát khi module RỬA ĐÁ tắt"] = "Sound played when WASHING stops",
        ["THRESHOLD DETECT TẮT"] = "STOP DETECT THRESHOLD",
        ["ĐẾM NGƯỢC"] = "COUNTDOWN",
        ["Kéo chuột để chọn vùng - Nhấn ESC để huỷ"] = "Drag to select a region - Press ESC to cancel",
        ["Click vào icon HUD cần chọn. Nhấn ESC để huỷ."] = "Click the HUD icon to select. Press ESC to cancel.",
        ["Chọn màu"] = "Choose color",
        ["Đỏ"] = "Red",
        ["Trắng"] = "White",
        ["Xanh"] = "Blue",
        ["Vàng"] = "Yellow",
        ["Huỷ"] = "Cancel",
        ["OK"] = "OK",
        ["GIẤY PHÉP LQAUTO"] = "LQAUTO LICENSE",
        ["Công cụ chỉ mở khi khóa hợp lệ, đúng máy và chưa hết hạn."] = "The tool opens only with a valid, machine-bound, unexpired license.",
        ["ID MÁY"] = "MACHINE ID",
        ["SAO CHÉP"] = "COPY",
        ["NHẬP KHÓA"] = "ENTER LICENSE",
        ["Dán khóa do app quản lí tạo vào đây..."] = "Paste the license generated by the admin app here...",
        ["XÓA KHÓA CŨ"] = "CLEAR OLD KEY",
        ["THOÁT"] = "EXIT",
        ["KÍCH HOẠT"] = "ACTIVATE",
        ["Đang kiểm tra bản cập nhật..."] = "Checking for updates...",
        ["Đang kết nối GitHub..."] = "Connecting to GitHub...",
        ["Vui lòng không tắt ứng dụng."] = "Please do not close the app.",
        ["Ứng dụng sẽ tự đóng, cài bản mới và mở lại sau khi tải xong."] = "The app will close, install the new version, and reopen after download.",
        ["MODULE STATE"] = "MODULE STATE",
        ["OVERLAY CONTROL"] = "OVERLAY CONTROL",
        ["HỆ GIỜ"] = "TIME SYSTEM",
        ["SCALE KHUNG"] = "FRAME SCALE",
        ["NỀN TRONG"] = "TRANSPARENT BACKGROUND",
        ["FONT ĐỒNG HỒ"] = "CLOCK FONT",
    };

    private static readonly Dictionary<string, string> EngToVie = BuildReverse();

    public static string Translate(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return value ?? string.Empty;

        value = RepairMojibake(value);
        value = value.Replace("LQTỰ ĐỘNG", "LQAUTO", StringComparison.Ordinal);

        Dictionary<string, string> map = EngToVie;

        if (map.TryGetValue(value, out string? translated))
            return translated;

        const string appNameMarker = "\uE000";
        string result = value.Replace("LQAUTO", appNameMarker, StringComparison.Ordinal);
        foreach ((string source, string target) in map)
        {
            if (source.Length > 2 && result.Contains(source, StringComparison.Ordinal))
                result = result.Replace(source, target, StringComparison.Ordinal);
        }

        return result.Replace(appNameMarker, "LQAUTO", StringComparison.Ordinal);
    }

    private static string RepairMojibake(string value)
    {
        if (!LooksLikeMojibake(value))
            return value;

        try
        {
            byte[] bytes = Encoding.GetEncoding(1252).GetBytes(value);
            string repaired = Encoding.UTF8.GetString(bytes);
            return repaired.Contains('\uFFFD', StringComparison.Ordinal) ? value : repaired;
        }
        catch
        {
            return value;
        }
    }

    private static bool LooksLikeMojibake(string value)
    {
        return value.Contains('Ã', StringComparison.Ordinal)
            || value.Contains('Ä', StringComparison.Ordinal)
            || value.Contains('â', StringComparison.Ordinal)
            || value.Contains("áº", StringComparison.Ordinal)
            || value.Contains("á»", StringComparison.Ordinal);
    }

    public static void Apply(Control? root)
    {
        if (root is null)
            return;

        ApplyToControl(root);
        foreach (Control child in GetChildren(root))
            Apply(child);
    }

    private static void ApplyToControl(Control control)
    {
        Watch(control);
        TranslateControlContent(control);
    }

    private static void Watch(Control control)
    {
        if (control.Classes.Contains(WatchClass))
            return;

        control.Classes.Add(WatchClass);
        control.PropertyChanged += (_, e) =>
        {
            if (_isTranslating)
                return;

            string name = e.Property.Name;
            if (name is "Text" or "Content" or "Watermark")
                TranslateControlContent(control);
        };
    }

    private static void TranslateControlContent(Control control)
    {
        _isTranslating = true;
        try
        {
        switch (control)
        {
            case TextBlock textBlock:
                textBlock.Text = Translate(textBlock.Text);
                break;
            case Button button when button.Content is string buttonText:
                button.Content = Translate(buttonText);
                break;
            case CheckBox checkBox when checkBox.Content is string checkText:
                checkBox.Content = Translate(checkText);
                break;
            case ComboBoxItem item when item.Content is string itemText:
                item.Content = Translate(itemText);
                break;
            case TextBox textBox:
                textBox.Watermark = Translate(textBox.Watermark);
                break;
        }

        if (ToolTip.GetTip(control) is string tooltip)
            ToolTip.SetTip(control, Translate(tooltip));
        }
        finally
        {
            _isTranslating = false;
        }
    }

    private static IEnumerable<Control> GetChildren(Control control)
    {
        switch (control)
        {
            case Panel panel:
                foreach (Control child in panel.Children)
                    yield return child;
                break;
            case Decorator decorator when decorator.Child is Control child:
                yield return child;
                break;
            case ContentControl contentControl when contentControl.Content is Control child:
                yield return child;
                break;
            case ItemsControl itemsControl:
                foreach (object? item in itemsControl.Items)
                {
                    if (item is Control child)
                        yield return child;
                }
                break;
        }
    }

    private static Dictionary<string, string> BuildReverse()
    {
        Dictionary<string, string> reverse = new(StringComparer.Ordinal);
        foreach ((string vie, string eng) in VieToEng)
            reverse.TryAdd(eng, vie);

        return reverse;
    }
}
