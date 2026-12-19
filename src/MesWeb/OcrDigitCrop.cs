using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace MesWeb
{
    /// <summary>
    /// Cắt "dải chữ số" từ ảnh bộ đếm shot (LCD 7 đoạn / bộ đếm cơ bánh số lăn) quanh box AI trả về.
    /// Tìm các chữ số (thành phần liên thông thẳng hàng), đo góc nghiêng, rồi xoay + cắt sát từ ẢNH GỐC
    /// ra bitmap cao 96px: chỉ 1 hàng chữ số nằm ngang. Không tìm được thì rơi về cắt theo box nới lề.
    /// Không phụ thuộc gì khác trong dự án.
    /// </summary>
    internal static class OcrDigitCrop
    {
        const int OutH = 96;
        const int MinW = 160;
        const int MaxW = 800;
        const int SearchH = 200;
        const double DenseCov = 0.70;

        /// <summary>Lần chạy gần nhất có dùng thuật toán tìm chữ số không (false = rơi về cắt theo box). Chỉ để kiểm thử.</summary>
        [ThreadStatic] internal static bool LastFound;
        [ThreadStatic] internal static double LastAngleDeg;
        [ThreadStatic] internal static int LastDigits;

        /// <summary>box = [ymin, xmin, ymax, xmax] thang 0..1000; quad (8 số x,y thang 0..1000, thứ tự đọc TL,TR,BR,BL) có thể null. Có quad hợp lệ thì hướng hàng số lấy theo cạnh TL→TR (có thể xoay 90/180/270). Trả bitmap 24bpp cao 96px (hoặc thấp hơn khi hàng quá dài) hoặc null khi không có vùng hợp lệ.</summary>
        public static Bitmap Crop(Bitmap src, int[] box, double[] quad, int expectDigits = 0)
        {
            LastFound = false; LastAngleDeg = 0; LastDigits = 0;
            if (src == null) return null;
            int w = src.Width, h = src.Height;
            if (w < 20 || h < 20) return null;

            // Quad -> điểm ảnh, ép thứ tự TL,TR,BR,BL (chiều kim đồng hồ trên ảnh, y xuống)
            double[] qp = null;
            if (quad != null && quad.Length == 8)
            {
                qp = new double[8];
                bool ok = true;
                for (int i = 0; i < 4; i++)
                {
                    if (double.IsNaN(quad[i * 2]) || double.IsNaN(quad[i * 2 + 1]) || double.IsInfinity(quad[i * 2]) || double.IsInfinity(quad[i * 2 + 1])) { ok = false; break; }
                    qp[i * 2] = Clamp(quad[i * 2], 0, 1000) * w / 1000.0;
                    qp[i * 2 + 1] = Clamp(quad[i * 2 + 1], 0, 1000) * h / 1000.0;
                }
                if (ok)
                {
                    double sa = 0;
                    for (int i = 0; i < 4; i++) { int j = (i + 1) & 3; sa += qp[i * 2] * qp[j * 2 + 1] - qp[j * 2] * qp[i * 2 + 1]; }
                    if (Math.Abs(sa) * 0.5 < 4.0) ok = false;
                    else if (sa < 0) qp = new[] { qp[0], qp[1], qp[6], qp[7], qp[4], qp[5], qp[2], qp[3] };
                }
                if (!ok) qp = null;
            }

            double px0, px1, py0, py1;
            if (box != null && box.Length == 4)
            {
                px0 = Clamp(box[1], 0, 1000) * w / 1000.0; px1 = Clamp(box[3], 0, 1000) * w / 1000.0;
                py0 = Clamp(box[0], 0, 1000) * h / 1000.0; py1 = Clamp(box[2], 0, 1000) * h / 1000.0;
            }
            else if (qp != null)
            {
                px0 = Math.Min(Math.Min(qp[0], qp[2]), Math.Min(qp[4], qp[6])); px1 = Math.Max(Math.Max(qp[0], qp[2]), Math.Max(qp[4], qp[6]));
                py0 = Math.Min(Math.Min(qp[1], qp[3]), Math.Min(qp[5], qp[7])); py1 = Math.Max(Math.Max(qp[1], qp[3]), Math.Max(qp[5], qp[7]));
            }
            else return null;
            if (px1 < px0) { double t = px0; px0 = px1; px1 = t; }
            if (py1 < py0) { double t = py0; py0 = py1; py1 = t; }
            // Box quá nhỏ: nới tối thiểu 16 x 8 px quanh tâm, kẹp trong ảnh
            if (px1 - px0 < 16) { double c = 0.5 * (px0 + px1); px0 = Math.Max(0, c - 8); px1 = Math.Min(w, c + 8); }
            if (py1 - py0 < 8) { double c = 0.5 * (py0 + py1); py0 = Math.Max(0, c - 4); py1 = Math.Min(h, c + 4); }
            if (px1 - px0 < 4 || py1 - py0 < 2) return null;

            byte[] buf = ReadBgr(src);
            if (buf == null) return null;

            // Hướng gốc của hàng số theo quad: cạnh TL→TR trung bình với BL→BR
            double phi = 0, qcx = 0, qcy = 0, qw = 0, qh = 0;
            bool oriented = false;
            if (qp != null)
            {
                double sx = (qp[2] - qp[0]) + (qp[4] - qp[6]), sy = (qp[3] - qp[1]) + (qp[5] - qp[7]);
                if (Math.Sqrt(sx * sx + sy * sy) >= 8.0)
                {
                    phi = Math.Atan2(sy, sx);
                    if (Math.Abs(phi) >= Math.PI / 180.0)
                    {
                        double mx = 0, my = 0;
                        for (int i = 0; i < 4; i++) { mx += qp[i * 2] * 0.25; my += qp[i * 2 + 1] * 0.25; }
                        double cp = Math.Cos(phi), sp = Math.Sin(phi);
                        double umin = double.MaxValue, umax = double.MinValue, vmin = double.MaxValue, vmax = double.MinValue;
                        for (int i = 0; i < 4; i++)
                        {
                            double dx = qp[i * 2] - mx, dy = qp[i * 2 + 1] - my;
                            double u = dx * cp + dy * sp, v = -dx * sp + dy * cp;
                            if (u < umin) umin = u; if (u > umax) umax = u; if (v < vmin) vmin = v; if (v > vmax) vmax = v;
                        }
                        qw = Math.Max(16.0, umax - umin); qh = Math.Max(8.0, vmax - vmin);
                        double uc = 0.5 * (umin + umax), vc = 0.5 * (vmin + vmax);
                        qcx = mx + uc * cp - vc * sp; qcy = my + uc * sp + vc * cp;
                        oriented = true;
                    }
                    else phi = 0;
                }
            }

            Bitmap result = null;
            try
            {
                if (oriented)
                {
                    double ex2 = 0.30 * qw, ey2 = Math.Max(0.30 * qh, 0.10 * qw);
                    int W2 = (int)Math.Ceiling(qw + 2 * ex2), H2 = (int)Math.Ceiling(qh + 2 * ey2);
                    if (W2 > 2400) { double k = 2400.0 / W2; W2 = 2400; }
                    if (H2 > 2400) H2 = 2400;
                    byte[] buf2 = RotateBgr(buf, w, h, qcx, qcy, phi, W2, H2);
                    double cx, cy, ang, rw, rh;
                    if (FindRow(buf2, W2, H2, 0, 0, W2, H2, ex2, ey2, ex2 + qw, ey2 + qh, expectDigits, out cx, out cy, out ang, out rw, out rh))
                    {
                        double a = cx - W2 * 0.5, b = cy - H2 * 0.5, cp = Math.Cos(phi), sp = Math.Sin(phi);
                        double ox = qcx + a * cp - b * sp, oy = qcy + a * sp + b * cp;
                        result = Render(buf, w, h, ox, oy, ang + phi, rw, rh);
                        if (result != null) { LastFound = true; LastAngleDeg = (ang + phi) * 180.0 / Math.PI; }
                    }
                }
                else
                {
                    double bw = px1 - px0, bh = py1 - py0;
                    double ex = 0.30 * bw, ey = Math.Max(0.30 * bh, 0.10 * bw);
                    double rx0 = Math.Max(0, px0 - ex), rx1 = Math.Min(w, px1 + ex);
                    double ry0 = Math.Max(0, py0 - ey), ry1 = Math.Min(h, py1 + ey);
                    double cx, cy, ang, rw, rh;
                    if (FindRow(buf, w, h, rx0, ry0, rx1, ry1, px0, py0, px1, py1, expectDigits, out cx, out cy, out ang, out rw, out rh))
                    {
                        result = Render(buf, w, h, cx, cy, ang, rw, rh);
                        if (result != null) LastFound = true;
                    }
                }
            }
            catch { if (result != null) { result.Dispose(); result = null; } LastFound = false; }

            if (result == null)
            {
                // Dự phòng: vùng nới 8% ngang / 20% dọc, theo hướng gốc của quad (0 khi không có quad)
                try
                {
                    if (oriented) result = Render(buf, w, h, qcx, qcy, phi, qw * 1.08, qh * 1.20);
                    else result = Render(buf, w, h, (px0 + px1) * 0.5, (py0 + py1) * 0.5, 0.0, (px1 - px0) * 1.08, (py1 - py0) * 1.20);
                }
                catch { if (result != null) { result.Dispose(); result = null; } }
            }
            if (result == null) result = BoxCropGdi(src, px0, py0, px1, py1);
            return result;
        }

        /// <summary>Dự phòng cuối: cắt box bằng GDI+, không xoay.</summary>
        static Bitmap BoxCropGdi(Bitmap src, double x0, double y0, double x1, double y1)
        {
            try
            {
                double bw = x1 - x0, bh = y1 - y0;
                if (bw < 2 || bh < 2) return null;
                int dw = (int)Math.Max(MinW, Math.Min(MaxW, Math.Round(OutH * bw / bh)));
                var dst = new Bitmap(dw, OutH, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(dst))
                    g.DrawImage(src, new Rectangle(0, 0, dw, OutH), new RectangleF((float)x0, (float)y0, (float)bw, (float)bh), GraphicsUnit.Pixel);
                return dst;
            }
            catch { return null; }
        }

        /// <summary>Tạo ảnh phụ W2 x H2 tâm (cx,cy) ảnh gốc, xoay sao cho trục ngang của ảnh phụ trùng hướng phi; ngoài biên lặp biên.</summary>
        static byte[] RotateBgr(byte[] buf, int w, int h, double cx, double cy, double phi, int W2, int H2)
        {
            var o = new byte[W2 * H2 * 3];
            double cp = Math.Cos(phi), sp = Math.Sin(phi);
            for (int y = 0; y < H2; y++)
            {
                double bb = y + 0.5 - H2 * 0.5;
                for (int x = 0; x < W2; x++)
                {
                    double aa = x + 0.5 - W2 * 0.5;
                    double b = 0, g = 0, r = 0;
                    Bilinear(buf, w, h, cx + aa * cp - bb * sp, cy + aa * sp + bb * cp, ref b, ref g, ref r);
                    int i = (y * W2 + x) * 3;
                    o[i] = (byte)(b + 0.5); o[i + 1] = (byte)(g + 0.5); o[i + 2] = (byte)(r + 0.5);
                }
            }
            return o;
        }

        static double Clamp(double v, double lo, double hi) { return v < lo ? lo : (v > hi ? hi : v); }

        // ---------------------------------------------------------------- đọc điểm ảnh

        static byte[] ReadBgr(Bitmap src)
        {
            int w = src.Width, h = src.Height, rowBytes = w * 3;
            var buf = new byte[rowBytes * h];
            Bitmap tmp = null;
            Bitmap use = src;
            try
            {
                if (src.PixelFormat != PixelFormat.Format24bppRgb)
                {
                    tmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
                    using (var g = Graphics.FromImage(tmp)) g.DrawImage(src, new Rectangle(0, 0, w, h), new Rectangle(0, 0, w, h), GraphicsUnit.Pixel);
                    use = tmp;
                }
                var bd = use.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    for (int r = 0; r < h; r++)
                        System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(bd.Scan0, r * bd.Stride), buf, r * rowBytes, rowBytes);
                }
                finally { use.UnlockBits(bd); }
            }
            finally { if (tmp != null) tmp.Dispose(); }
            return buf;
        }

        // ---------------------------------------------------------------- tìm hàng chữ số

        sealed class Band
        {
            public double Score, Angle;
            public int V0, V1;          // dải hàng (hàng của lưới đã xoay thẳng)
            public int U0, U1;          // biên ngang của chuỗi chữ số
            public double Wd;           // bề rộng 1 chữ số
            public double Pitch;        // bước giữa 2 chữ số liền kề
            public int N;
        }

        static bool FindRow(byte[] buf, int w, int h, double rx0, double ry0, double rx1, double ry1,
            double bx0, double by0, double bx1, double by1, int expectDigits,
            out double cx, out double cy, out double ang, out double rw, out double rh)
        {
            cx = cy = ang = rw = rh = 0;
            double regW = rx1 - rx0, regH = ry1 - ry0;
            if (regW < 16 || regH < 8) return false;

            double s = SearchH / regH;
            if (s > 2.0) s = 2.0;
            int gw = Math.Max(16, (int)Math.Round(regW * s)), gh = Math.Max(8, (int)Math.Round(regH * s));
            if (gw > 1600) gw = 1600;
            double sx = gw / regW, sy = gh / regH;
            var gray = SampleGray(buf, w, h, rx0, ry0, regW, regH, gw, gh);

            // Độ tương phản đo trong box (chữ số + nền), không tính khung / nhãn trắng ngoài box
            int ca = Math.Max(0, (int)((bx0 - rx0) * sx)), cb = Math.Min(gw, (int)((bx1 - rx0) * sx) + 1);
            int cc = Math.Max(0, (int)((by0 - ry0) * sy)), cd = Math.Min(gh, (int)((by1 - ry0) * sy) + 1);
            var hist = new int[256]; int hn = 0;
            for (int y = cc; y < cd; y++) for (int x = ca; x < cb; x++) { hist[gray[y * gw + x]]++; hn++; }
            if (hn < 16) { for (int i = 0; i < gray.Length; i++) hist[gray[i]]++; hn = gray.Length; }
            double contrast = Math.Max(10, Percentile(hist, hn, 0.95) - Percentile(hist, hn, 0.05));
            const double tf = 0.07;
            double thr = Math.Max(4.0, tf * contrast);
            int win = Math.Max(6, (int)(gh * 0.10));

            // Box trong lưới tìm
            double gbx0 = (bx0 - rx0) * sx, gbx1 = (bx1 - rx0) * sx, gby0 = (by0 - ry0) * sy, gby1 = (by1 - ry0) * sy;
            var integral = BuildIntegral(gray, gw, gh);

            Band best = null;
            for (int pol = 0; pol < 2; pol++)
            {
                var fg0 = CleanMask(Binarize(gray, integral, gw, gh, win, thr, pol == 0), gw, gh);
                double th = EstimateAngle(fg0, gw, gh, gbx0, gby0, gbx1, gby1);
                var g2 = Deskew(gray, gw, gh, th);
                var ii2 = BuildIntegral(g2, gw, gh);
                var fg2 = CleanMask(Binarize(g2, ii2, gw, gh, win, thr, pol == 0), gw, gh);
                // tâm box sau khi xoay
                double dx = 0.5 * (gbx0 + gbx1) - gw * 0.5, dy = 0.5 * (gby0 + gby1) - gh * 0.5;
                double cth = Math.Cos(th), sth = Math.Sin(th);
                double boxCv = gh * 0.5 + (-dx * sth + dy * cth);
                double boxHg = gby1 - gby0;
                double boxCu = gw * 0.5 + (dx * cth + dy * sth), boxWg = gbx1 - gbx0;
                var b = FindBand(fg2, gw, gh, boxCv, boxHg, boxCu, boxWg, expectDigits);
                if (b != null)
                {
                    b.Angle = th;
                    if (best == null || b.Score > best.Score) best = b;
                }
            }
            if (best == null) return false;

            // tâm + kích thước hình chữ nhật trong lưới xoay -> tọa độ vùng tìm -> ảnh gốc
            double mu = 0.5 * (best.U0 + best.U1 + 1), mv = 0.5 * (best.V0 + best.V1 + 1);
            double a = mu - gw * 0.5, bb = mv - gh * 0.5;
            double ct = Math.Cos(best.Angle), st = Math.Sin(best.Angle);
            double gx = gw * 0.5 + a * ct - bb * st, gy = gh * 0.5 + a * st + bb * ct;
            cx = rx0 + gx / sx; cy = ry0 + gy / sy;
            ang = best.Angle;
            rw = (best.U1 - best.U0 + 1 + best.Wd) / sx;
            rh = (best.V1 - best.V0 + 1) * 1.20 / sy;
            LastAngleDeg = best.Angle * 180.0 / Math.PI;
            LastDigits = best.N;
            if (rw < 8 || rh < 4) return false;
            if (rw / rh > 6.2 || best.Wd < 0.22 * (best.V1 - best.V0 + 1)) return false; // hàng chữ số thật có tỉ lệ ~3..6
            return true;
        }

        /// <summary>Góc nghiêng (rad) làm các đường ngang của nét mực sắc nhất: cực đại tổng bình phương đạo hàm biểu đồ chiếu hàng.</summary>
        static double EstimateAngle(bool[] fg, int gw, int gh, double bx0, double by0, double bx1, double by1)
        {
            int xa = Math.Max(0, (int)bx0), xb = Math.Min(gw - 1, (int)bx1), ya = Math.Max(0, (int)by0), yb = Math.Min(gh - 1, (int)by1);
            var xs = new List<int>(); var ys = new List<int>();
            for (int y = ya; y <= yb; y++) for (int x = xa; x <= xb; x++) if (fg[y * gw + x]) { xs.Add(x); ys.Add(y); }
            if (xs.Count < 30) return 0;
            double cx = gw * 0.5, cy = gh * 0.5;
            int off = gw + gh;
            var prof = new int[2 * off + 2];
            double bestS = -1, bestT = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                double t0 = pass == 0 ? -30.0 : bestT * 180 / Math.PI - 1.0, t1 = pass == 0 ? 30.0 : bestT * 180 / Math.PI + 1.0, step = pass == 0 ? 1.0 : 0.25;
                if (pass == 1) bestS = -1;
                for (double td = t0; td <= t1 + 1e-9; td += step)
                {
                    double t = td * Math.PI / 180.0, c = Math.Cos(t), sn = Math.Sin(t);
                    Array.Clear(prof, 0, prof.Length);
                    for (int i = 0; i < xs.Count; i++)
                    {
                        int v = (int)Math.Round(-(xs[i] - cx) * sn + (ys[i] - cy) * c) + off;
                        prof[v]++;
                    }
                    double sc = 0;
                    for (int i = 1; i < prof.Length; i++) { double d = prof[i] - prof[i - 1]; sc += d * d; }
                    if (sc > bestS) { bestS = sc; bestT = t; }
                }
            }
            return bestT;
        }

        /// <summary>Xoay xám quanh tâm lưới sao cho hướng hàng (góc th) nằm ngang; ngoài biên lặp biên.</summary>
        static byte[] Deskew(byte[] g, int gw, int gh, double th)
        {
            var o = new byte[g.Length];
            double c = Math.Cos(th), sn = Math.Sin(th), cx = gw * 0.5, cy = gh * 0.5;
            for (int y = 0; y < gh; y++)
            {
                double bb = y + 0.5 - cy;
                for (int x = 0; x < gw; x++)
                {
                    double aa = x + 0.5 - cx;
                    double sxp = cx + aa * c - bb * sn - 0.5, syp = cy + aa * sn + bb * c - 0.5;
                    if (sxp < 0) sxp = 0; else if (sxp > gw - 1) sxp = gw - 1;
                    if (syp < 0) syp = 0; else if (syp > gh - 1) syp = gh - 1;
                    int x0 = (int)sxp, y0 = (int)syp, x1 = x0 + 1 < gw ? x0 + 1 : x0, y1 = y0 + 1 < gh ? y0 + 1 : y0;
                    double fx = sxp - x0, fy = syp - y0;
                    double v = (1 - fx) * (1 - fy) * g[y0 * gw + x0] + fx * (1 - fy) * g[y0 * gw + x1] + (1 - fx) * fy * g[y1 * gw + x0] + fx * fy * g[y1 * gw + x1];
                    o[y * gw + x] = (byte)(v + 0.5);
                }
            }
            return o;
        }

        sealed class Clu { public int A, B; public int R0, R1; }

        /// <summary>Tìm dải ngang chứa chuỗi chữ số trong mặt nạ đã xoay thẳng: thử mọi (đỉnh, cao), gom cột có mực thành cụm giống chữ số.</summary>
        static Band FindBand(bool[] fg, int gw, int gh, double boxCv, double boxH, double boxCu, double boxW, int expectDigits)
        {
            int W1 = gw + 1;
            var ii = new int[W1 * (gh + 1)];
            for (int y = 0; y < gh; y++)
            {
                int row = 0;
                for (int x = 0; x < gw; x++)
                {
                    if (fg[y * gw + x]) row++;
                    ii[(y + 1) * W1 + x + 1] = ii[y * W1 + x + 1] + row;
                }
            }
            Func<int, int, int, int, int> box = (xa, ya, xb, yb) => ii[yb * W1 + xb] - ii[ya * W1 + xb] - ii[yb * W1 + xa] + ii[ya * W1 + xa]; // [xa,xb) x [ya,yb)

            int hmin = Math.Max(8, (int)(0.12 * gh));
            int hmax = Math.Min((int)(0.85 * gh), (int)Math.Max(hmin + 2, boxH * 1.05));
            int hstep = Math.Max(2, (int)(0.02 * gh));
            Band best = null;
            var clus = new List<Clu>();
            var act = new bool[gw];
            for (int hd = hmin; hd <= hmax; hd += hstep)
            {
                for (int v0 = 0; v0 + hd <= gh; v0 += 2)
                {
                    int v1 = v0 + hd;
                    // cột có mực
                    int inkMin = Math.Max(1, (int)(0.10 * hd));
                    for (int x = 0; x < gw; x++) act[x] = box(x, v0, x + 1, v1) >= inkMin;
                    // gom cụm, nối khe nhỏ
                    int bridge = Math.Max(2, (int)(0.04 * hd));
                    clus.Clear();
                    int ca = -1, last = -1;
                    for (int x = 0; x <= gw; x++)
                    {
                        bool on = x < gw && act[x];
                        if (on) { if (ca < 0) ca = x; last = x; }
                        else if (ca >= 0 && (x >= gw || x - last > bridge)) { clus.Add(new Clu { A = ca, B = last }); ca = -1; }
                    }
                    if (clus.Count < 3) continue;
                    // cụm hợp lệ: bề rộng + phủ dọc
                    double covSum = 0; int nv = 0;
                    var valid = new List<Clu>();
                    foreach (var c in clus)
                    {
                        int cw = c.B - c.A + 1;
                        if (cw < 0.08 * hd || cw > 1.0 * hd) continue;
                        int r0 = -1, r1 = -1, dense = 0;
                        int rowMin = Math.Max(2, (int)(0.15 * cw));
                        for (int y = v0; y < v1; y++)
                            if (box(c.A, y, c.B + 1, y + 1) >= rowMin) { if (r0 < 0) r0 = y; r1 = y; dense++; }
                        if (r0 < 0) continue;
                        double cov = dense / (double)hd;
                        if (cov < DenseCov) continue;
                        c.R0 = r0; c.R1 = r1;
                        valid.Add(c); covSum += cov; nv++;
                    }
                    if (nv < 3) continue;
                    // chuỗi dài nhất các cụm hợp lệ liên tiếp, cách nhau <= 1.0 hd
                    int bs = 0, bl = 0, cs = 0;
                    for (int i = 1; i <= valid.Count; i++)
                    {
                        bool brk = i == valid.Count || (valid[i].A - valid[i - 1].B) > 0.6 * hd;
                        if (brk) { if (i - cs > bl) { bl = i - cs; bs = cs; } cs = i; }
                    }
                    if (bl < 3) continue;
                    var chain = valid.GetRange(bs, bl);
                    // bỏ cụm đầu/cuối là khung (mực tiếp diễn dày phía trên và phía dưới dải)
                    bool changed = true;
                    while (changed && chain.Count >= 3)
                    {
                        changed = false;
                        if (IsFrame(box, chain[0], v0, v1, hd, gh)) { chain.RemoveAt(0); changed = true; }
                        else if (IsFrame(box, chain[chain.Count - 1], v0, v1, hd, gh)) { chain.RemoveAt(chain.Count - 1); changed = true; }
                    }
                    if (chain.Count < 3) continue;
                    double cov2 = 0; foreach (var c in chain) cov2 += (c.R1 - c.R0 + 1) / (double)hd;
                    cov2 /= chain.Count;
                    // đều đặn: khoảng cách tâm giữa các cụm liền kề gần bằng bước chữ số
                    var sp = new List<double>();
                    for (int i = 1; i < chain.Count; i++) sp.Add(0.5 * (chain[i].A + chain[i].B) - 0.5 * (chain[i - 1].A + chain[i - 1].B));
                    var spSorted = new List<double>(sp); spSorted.Sort();
                    double pitch = spSorted[spSorted.Count / 2];
                    int okSp = 0; foreach (double d in sp) if (Math.Abs(d - pitch) <= 0.40 * pitch) okSp++;
                    double regular = okSp / (double)sp.Count;
                    double dv = 0.5 * (v0 + v1) - boxCv;
                    if (Math.Abs(dv) > 0.5 * boxH) continue;
                    double wgt = 1.0 / (1.0 + Math.Pow(dv / Math.Max(4.0, 0.55 * boxH), 4));
                    double ext = chain[chain.Count - 1].B - chain[0].A + 1;
                    double fW = Math.Min(1.0, ext / (0.65 * Math.Max(1.0, boxW)));
                    double fC = 1.0 / (1.0 + Math.Pow((0.5 * (chain[0].A + chain[chain.Count - 1].B) - boxCu) / Math.Max(8.0, 0.40 * boxW), 4));
                    double score = chain.Count * hd * cov2 * cov2 * wgt * regular * regular * fW * fC;
                    if (best != null && score <= best.Score) continue;
                    // phạt dải chứa hàng trống (nhiều hàng chồng nhau) hoặc cắt ngang chữ số
                    {
                        var ri = new int[hd + 4];
                        for (int y = v0 - 2; y < v1 + 2; y++)
                        {
                            int sum = 0;
                            if (y >= 0 && y < gh) foreach (var c in chain) sum += box(c.A, y, c.B + 1, y + 1);
                            ri[y - (v0 - 2)] = sum;
                        }
                        var inner = new int[hd]; Array.Copy(ri, 2, inner, 0, hd); Array.Sort(inner);
                        double med = Math.Max(1, inner[hd / 2]);
                        int gaps = 0;
                        for (int y = 2; y < hd + 2; y++) if (ri[y] < 0.30 * med) gaps++;
                        double gapFrac = gaps / (double)hd;
                        double cut = Math.Max(0.5 * (ri[0] + ri[1]), 0.5 * (ri[hd + 2] + ri[hd + 3])) / med;
                        score *= Math.Max(0.0, 1.0 - 4.0 * gapFrac);
                        if (cut > 0.5) score *= 0.6;
                    }
                    if (best == null || score > best.Score)
                    {
                        var ws = new List<double>();
                        foreach (var c in chain) { int cw = c.B - c.A + 1; if (cw >= 0.35 * hd) ws.Add(cw); }
                        double wd;
                        if (ws.Count > 0) { ws.Sort(); wd = ws[ws.Count / 2]; } else wd = 0.55 * hd;
                        if (wd > 0.9 * hd) wd = 0.9 * hd;
                        best = new Band { Pitch = pitch, Score = score, V0 = v0, V1 = v1 - 1, U0 = chain[0].A, U1 = chain[chain.Count - 1].B, Wd = wd, N = chain.Count };
                        // biên dọc: theo mực của chuỗi
                        double rv0 = 0, rv1 = 0; var r0s = new List<int>(); var r1s = new List<int>();
                        foreach (var c in chain) { r0s.Add(c.R0); r1s.Add(c.R1); }
                        r0s.Sort(); r1s.Sort();
                        rv0 = r0s[r0s.Count / 2]; rv1 = r1s[r1s.Count / 2];
                        best.V0 = (int)rv0; best.V1 = (int)rv1;
                        // nới hoặc co theo mật độ mực từng hàng của chuỗi
                        RefineRows(box, best, chain, gh);
                    }
                }
            }
            if (best != null) ExtendBand(box, fg, gw, gh, best, expectDigits, boxCu, boxW);
            if (best != null && (best.U1 - best.U0 + 1) < 0.25 * boxW) return null;
            return best;
        }

        /// <summary>Nối thêm chữ số mờ ở hai đầu chuỗi (cụm cột nới lỏng), rồi bù theo số chữ số AI đọc nếu còn thiếu và box còn chỗ.</summary>
        static void ExtendBand(Func<int, int, int, int, int> box, bool[] fg, int gw, int gh, Band b, int expectDigits, double boxCu, double boxW)
        {
            int hd = b.V1 - b.V0 + 1;
            if (hd < 6) return;
            int inkMin = Math.Max(1, (int)(0.05 * hd));
            int bridge = Math.Max(2, (int)(0.04 * hd));
            var clus = new List<Clu>();
            int ca = -1, last = -1;
            for (int x = 0; x <= gw; x++)
            {
                bool on = x < gw && box(x, b.V0, x + 1, b.V1 + 1) >= inkMin;
                if (on) { if (ca < 0) ca = x; last = x; }
                else if (ca >= 0 && (x >= gw || x - last > bridge)) { clus.Add(new Clu { A = ca, B = last }); ca = -1; }
            }
            double maxGap = 0.55 * hd + 1;
            bool grew = true; int guard = 0;
            while (grew && guard++ < 6)
            {
                grew = false;
                foreach (var c in clus)
                {
                    int cw = c.B - c.A + 1;
                    if (cw < 0.06 * hd || cw > 0.95 * hd) continue;
                    bool right = c.A > b.U1 && c.A - b.U1 <= maxGap;
                    bool left = c.B < b.U0 && b.U0 - c.B <= maxGap;
                    if (!right && !left) continue;
                    int r0 = -1, r1 = -1;
                    for (int y = b.V0; y <= b.V1; y++) if (box(c.A, y, c.B + 1, y + 1) > 0) { if (r0 < 0) r0 = y; r1 = y; }
                    if (r0 < 0 || (r1 - r0 + 1) < 0.60 * hd) continue;
                    if (IsFrame(box, c, b.V0, b.V1 + 1, hd, gh)) continue;
                    if (right) b.U1 = c.B; else b.U0 = c.A;
                    b.N++; grew = true;
                }
            }
            if (expectDigits > b.N && expectDigits - b.N <= 4 && b.Pitch > 0)
            {
                int miss = expectDigits - b.N;
                for (int i = 0; i < miss; i++)
                {
                    double roomL = b.U0 - (boxCu - 0.5 * boxW), roomR = (boxCu + 0.5 * boxW) - b.U1;
                    if (Math.Max(roomL, roomR) < 0.55 * b.Pitch) break;
                    if (roomR >= roomL) b.U1 = (int)Math.Min(gw - 1, b.U1 + b.Pitch); else b.U0 = (int)Math.Max(0, b.U0 - b.Pitch);
                    b.N++;
                }
            }
        }

        static bool IsFrame(Func<int, int, int, int, int> box, Clu c, int v0, int v1, int hd, int gh)
        {
            int ya1 = v0 - (int)(0.10 * hd), ya0 = v0 - (int)(0.45 * hd);
            int yb0 = v1 + (int)(0.10 * hd), yb1 = v1 + (int)(0.45 * hd);
            if (ya0 < 0 || yb1 > gh) return false;
            int cw = c.B - c.A + 1;
            double up = box(c.A, ya0, c.B + 1, ya1) / (double)(cw * Math.Max(1, ya1 - ya0));
            double dn = box(c.A, yb0, c.B + 1, yb1) / (double)(cw * Math.Max(1, yb1 - yb0));
            return up >= 0.55 && dn >= 0.55;
        }

        static void RefineRows(Func<int, int, int, int, int> box, Band b, List<Clu> chain, int gh)
        {
            int width = 0; foreach (var c in chain) width += c.B - c.A + 1;
            var rowInk = new Func<int, int>(y =>
            {
                if (y < 0 || y >= gh) return 0;
                int s = 0; foreach (var c in chain) s += box(c.A, y, c.B + 1, y + 1);
                return s;
            });
            var vals = new List<int>();
            for (int y = b.V0; y <= b.V1; y++) vals.Add(rowInk(y));
            vals.Sort();
            double tau = 0.30 * vals[vals.Count / 2];
            if (tau < 1) tau = 1;
            int lim = (int)(0.30 * (b.V1 - b.V0 + 1));
            // co vào
            while (b.V0 < b.V1 && rowInk(b.V0) < tau) b.V0++;
            while (b.V1 > b.V0 && rowInk(b.V1) < tau) b.V1--;
            // nới ra tối đa lim hàng khi hàng kế vẫn còn mực
            int k = 0; while (k < lim && rowInk(b.V0 - 1) >= tau) { b.V0--; k++; }
            k = 0; while (k < lim && rowInk(b.V1 + 1) >= tau) { b.V1++; k++; }
        }

        /// <summary>Bỏ hạt nhiễu nhỏ và khối quá lớn (khung, viền) khỏi mặt nạ nền trước.</summary>
        static bool[] CleanMask(bool[] fg, int gw, int gh)
        {
            var res = new bool[fg.Length];
            var seen = new bool[fg.Length];
            var stack = new int[fg.Length];
            var pix = new List<int>();
            int minArea = Math.Max(10, (int)(0.0008 * gh * gh));
            for (int p0 = 0; p0 < fg.Length; p0++)
            {
                if (!fg[p0] || seen[p0]) continue;
                pix.Clear();
                int sp = 0; stack[sp++] = p0; seen[p0] = true;
                int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
                while (sp > 0)
                {
                    int p = stack[--sp]; pix.Add(p);
                    int y = p / gw, x = p - y * gw;
                    if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int yy = y + dy; if (yy < 0 || yy >= gh) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx; if (xx < 0 || xx >= gw) continue;
                            int q = yy * gw + xx;
                            if (fg[q] && !seen[q]) { seen[q] = true; stack[sp++] = q; }
                        }
                    }
                }
                int bw = maxX - minX + 1, bh = maxY - minY + 1;
                if (pix.Count < minArea) continue;
                if (bh > 0.75 * gh || bw > 0.60 * gw) continue;
                foreach (int p in pix) res[p] = true;
            }
            return res;
        }

        static int Percentile(int[] hist, int total, double p)
        {
            long target = (long)(total * p), acc = 0;
            for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc >= target) return i; }
            return 255;
        }

        static byte[] SampleGray(byte[] buf, int w, int h, double x0, double y0, double rw, double rh, int gw, int gh)
        {
            var g = new byte[gw * gh];
            double stepX = rw / gw, stepY = rh / gh;
            int nx = Math.Max(1, Math.Min(4, (int)Math.Round(stepX))), ny = Math.Max(1, Math.Min(4, (int)Math.Round(stepY)));
            for (int j = 0; j < gh; j++)
            {
                for (int i = 0; i < gw; i++)
                {
                    double acc = 0;
                    for (int b = 0; b < ny; b++)
                    {
                        double yy = y0 + (j + (b + 0.5) / ny) * stepY;
                        int yi = (int)yy; if (yi < 0) yi = 0; else if (yi > h - 1) yi = h - 1;
                        for (int a = 0; a < nx; a++)
                        {
                            double xx = x0 + (i + (a + 0.5) / nx) * stepX;
                            int xi = (int)xx; if (xi < 0) xi = 0; else if (xi > w - 1) xi = w - 1;
                            int o = yi * w * 3 + xi * 3;
                            acc += 0.114 * buf[o] + 0.587 * buf[o + 1] + 0.299 * buf[o + 2];
                        }
                    }
                    g[j * gw + i] = (byte)(acc / (nx * ny) + 0.5);
                }
            }
            return g;
        }

        static int[] BuildIntegral(byte[] g, int gw, int gh)
        {
            int W1 = gw + 1;
            var ii = new int[W1 * (gh + 1)];
            for (int y = 0; y < gh; y++)
            {
                int row = 0;
                for (int x = 0; x < gw; x++)
                {
                    row += g[y * gw + x];
                    ii[(y + 1) * W1 + x + 1] = ii[y * W1 + x + 1] + row;
                }
            }
            return ii;
        }

        static bool[] Binarize(byte[] g, int[] ii, int gw, int gh, int win, double thr, bool darkFg)
        {
            var fg = new bool[gw * gh];
            int W1 = gw + 1;
            for (int y = 0; y < gh; y++)
            {
                int y0 = Math.Max(0, y - win), y1 = Math.Min(gh, y + win + 1);
                for (int x = 0; x < gw; x++)
                {
                    int x0 = Math.Max(0, x - win), x1 = Math.Min(gw, x + win + 1);
                    int sum = ii[y1 * W1 + x1] - ii[y0 * W1 + x1] - ii[y1 * W1 + x0] + ii[y0 * W1 + x0];
                    double mean = (double)sum / ((x1 - x0) * (y1 - y0));
                    double v = g[y * gw + x];
                    fg[y * gw + x] = darkFg ? (v < mean - thr) : (v > mean + thr);
                }
            }
            return fg;
        }

        // ---------------------------------------------------------------- xuất ảnh

        /// <summary>Lấy mẫu hình chữ nhật xoay (tâm cx,cy; góc ang rad; dài rw x cao rh, tọa độ ảnh gốc) ra bitmap cao 96px.</summary>
        static Bitmap Render(byte[] buf, int w, int h, double cx, double cy, double ang, double rw, double rh)
        {
            if (rw < 4 || rh < 2) return null;
            if (rw / rh * OutH < MinW) rw = rh * MinW / (double)OutH;
            int outH = OutH;
            int dstW = (int)Math.Round(OutH * rw / rh);
            if (dstW > MaxW)
            {
                // Giữ tỉ lệ: giảm chiều cao thay vì co ngang
                dstW = MaxW;
                outH = (int)Math.Max(48, Math.Round(MaxW * rh / rw));
            }
            if (dstW < MinW) dstW = MinW;
            double ux = Math.Cos(ang), uy = Math.Sin(ang), vx = -uy, vy = ux;

            int n = (int)Math.Ceiling(rh / outH); if (n < 1) n = 1; if (n > 3) n = 3;
            var dst = new Bitmap(dstW, outH, PixelFormat.Format24bppRgb);
            try
            {
                var bd = dst.LockBits(new Rectangle(0, 0, dstW, outH), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                var row = new byte[Math.Abs(bd.Stride)];
                try
                {
                    for (int j = 0; j < outH; j++)
                    {
                        Array.Clear(row, 0, row.Length);
                        for (int i = 0; i < dstW; i++)
                        {
                            double r = 0, g = 0, b = 0;
                            for (int sj = 0; sj < n; sj++)
                            {
                                double bb = ((j + (sj + 0.5) / n) / outH - 0.5) * rh;
                                for (int si = 0; si < n; si++)
                                {
                                    double aa = ((i + (si + 0.5) / n) / dstW - 0.5) * rw;
                                    double sx = cx + aa * ux + bb * vx, sy = cy + aa * uy + bb * vy;
                                    Bilinear(buf, w, h, sx, sy, ref b, ref g, ref r);
                                }
                            }
                            double inv = 1.0 / (n * n);
                            row[i * 3] = (byte)Math.Max(0, Math.Min(255, (int)(b * inv + 0.5)));
                            row[i * 3 + 1] = (byte)Math.Max(0, Math.Min(255, (int)(g * inv + 0.5)));
                            row[i * 3 + 2] = (byte)Math.Max(0, Math.Min(255, (int)(r * inv + 0.5)));
                        }
                        System.Runtime.InteropServices.Marshal.Copy(row, 0, IntPtr.Add(bd.Scan0, j * bd.Stride), Math.Min(row.Length, dstW * 3));
                    }
                }
                finally { dst.UnlockBits(bd); }
                return dst;
            }
            catch { dst.Dispose(); throw; }
        }

        static void Bilinear(byte[] buf, int w, int h, double x, double y, ref double b, ref double g, ref double r)
        {
            x -= 0.5; y -= 0.5;
            if (x < 0) x = 0; else if (x > w - 1) x = w - 1;
            if (y < 0) y = 0; else if (y > h - 1) y = h - 1;
            int x0 = (int)x, y0 = (int)y;
            int x1 = x0 + 1 < w ? x0 + 1 : x0, y1 = y0 + 1 < h ? y0 + 1 : y0;
            double fx = x - x0, fy = y - y0;
            double w00 = (1 - fx) * (1 - fy), w10 = fx * (1 - fy), w01 = (1 - fx) * fy, w11 = fx * fy;
            int o00 = (y0 * w + x0) * 3, o10 = (y0 * w + x1) * 3, o01 = (y1 * w + x0) * 3, o11 = (y1 * w + x1) * 3;
            b += w00 * buf[o00] + w10 * buf[o10] + w01 * buf[o01] + w11 * buf[o11];
            g += w00 * buf[o00 + 1] + w10 * buf[o10 + 1] + w01 * buf[o01 + 1] + w11 * buf[o11 + 1];
            r += w00 * buf[o00 + 2] + w10 * buf[o10 + 2] + w01 * buf[o01 + 2] + w11 * buf[o11 + 2];
        }
    }
}
