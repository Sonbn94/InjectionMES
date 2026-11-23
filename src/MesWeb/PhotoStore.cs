using System;
using System.IO;

namespace MesWeb
{
    /// <summary>
    /// Lưu ảnh JPEG gửi lên (data URL): kiểm tra, đóng dấu ngày giờ (PhotoStamp; lỗi đóng dấu thì lưu ảnh gốc + ghi nhật ký),
    /// ghi vào PhotoDir. Dùng chung cho ảnh bộ đếm khuôn và ảnh check sheet – mọi chỗ tải ảnh mới PHẢI đi qua đây để có dấu.
    /// </summary>
    internal static class PhotoStore
    {
        public const int MaxBytes = 4 * 1024 * 1024;

        /// <summary>Trả đường dẫn tương đối trong PhotoDir, null nếu dataUrl trống.</summary>
        public static string Save(string dataUrl, string relDir, string fileName, string stampText)
        {
            if (string.IsNullOrEmpty(dataUrl)) return null;
            int i = dataUrl.IndexOf("base64,", StringComparison.Ordinal);
            byte[] data;
            try { data = Convert.FromBase64String(i >= 0 ? dataUrl.Substring(i + 7) : dataUrl); }
            catch (FormatException) { throw new ApiException(400, "Ảnh gửi lên không hợp lệ."); }
            if (data.Length < 100 || data[0] != 0xFF || data[1] != 0xD8) throw new ApiException(400, "Ảnh phải là JPEG.");
            if (data.Length > MaxBytes) throw new ApiException(413, "Ảnh quá lớn.");
            try { data = PhotoStamp.Apply(data, stampText); }
            catch (Exception ex) { Program.Log("Ảnh: không đóng dấu được (" + fileName + "), lưu ảnh gốc: " + ex.Message); }
            string rel = Path.Combine(relDir, fileName);
            string full = Path.Combine(MoldShotApi.PhotoDir, rel);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllBytes(full, data);
            }
            catch (Exception ex) { throw new ApiException(500, "Không lưu được ảnh vào " + MoldShotApi.PhotoDir + ": " + ex.Message); }
            return rel;
        }
    }
}
