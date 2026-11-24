using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;

namespace MesWeb
{
    /// <summary>
    /// Đóng dấu (time mark) lên ảnh JPEG làm bằng chứng: 1 dòng chữ trắng viền đen ở góc dưới trái, vẽ thẳng vào điểm ảnh.
    /// Mọi ảnh tải lên đều đi qua MoldShotApi.SavePhoto → gọi hàm này đúng 1 lần (không gọi lại trên ảnh đã dấu).
    /// </summary>
    internal static class PhotoStamp
    {
        /// <summary>Trả JPEG đã đóng dấu. Ném lỗi nếu không giải mã / vẽ được (người gọi phải không lưu ảnh).</summary>
        public static byte[] Apply(byte[] jpeg, string text)
        {
            using (var ms = new MemoryStream(jpeg))
            using (var src = Image.FromStream(ms))
            using (var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format24bppRgb))
            {
                bmp.SetResolution(96, 96);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.DrawImage(src, 0, 0, src.Width, src.Height);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.PageUnit = GraphicsUnit.Pixel;
                    Draw(g, bmp.Width, bmp.Height, text);
                }
                var enc = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
                using (var ep = new EncoderParameters(1))
                using (var o = new MemoryStream())
                {
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                    bmp.Save(o, enc, ep);
                    return o.ToArray();
                }
            }
        }

        static float Width(Graphics g, string text, float size)
        {
            using (var f = new Font("Arial", size, FontStyle.Bold, GraphicsUnit.Pixel)) return g.MeasureString(text, f).Width;
        }

        static void Draw(Graphics g, int w, int h, string text)
        {
            float size = Math.Max(12f, Math.Min(w, h) * 0.022f), margin = size * 0.6f, maxW = w - 2 * margin;
            string[] lines = { text };
            using (var f = new Font("Arial", size, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                // vừa 1 dòng: thu nhỏ chữ (tối thiểu 10 px); vẫn quá dài: tách 2 dòng (ngày giờ / phần còn lại)
                float s = size;
                while (s > 10f && Width(g, text, s) > maxW) s -= 1f;        // mỗi Font giải phóng ngay (GDI+), 24/11/2026
                size = s;
                if (Width(g, text, size) > maxW)
                {
                    int i = text.IndexOf(" · ", StringComparison.Ordinal);
                    if (i > 0) lines = new[] { text.Substring(0, i), text.Substring(i + 3) };
                }
            }
            using (var f = new Font("Arial", size, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var pen = new Pen(Color.Black, Math.Max(2f, size / 5f)) { LineJoin = LineJoin.Round })
            using (var fill = new SolidBrush(Color.White))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap })
            {
                float lh = f.GetHeight(g) * 1.05f, y = h - margin - lh * lines.Length;
                foreach (string ln in lines)
                {
                    using (var gp = new GraphicsPath())
                    {
                        gp.AddString(ln, f.FontFamily, (int)FontStyle.Bold, size, new PointF(margin, y), sf);
                        g.DrawPath(pen, gp);
                        g.FillPath(fill, gp);
                    }
                    y += lh;
                }
            }
        }
    }
}
