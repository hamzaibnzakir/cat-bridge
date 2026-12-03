using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using OpenCvSharp;
using OpenCvSharp.Dnn;

namespace DynamicIsland.FaceId;

public sealed record DetectedFace(Rect2f Box, Point2f[] Landmarks, float Score)
{
    public Point2f RightEye => Landmarks[0]; // the person's right eye (image left)
    public Point2f LeftEye => Landmarks[1];
    public Point2f Nose => Landmarks[2];
    public float EyeDistance => MathF.Max(1, MathF.Abs(LeftEye.X - RightEye.X));
}

/// <summary>
/// Face detection (YuNet) + face embeddings (SFace), both from the OpenCV model zoo.
/// Alignment reproduces OpenCV's FaceRecognizerSF.alignCrop (least-squares similarity onto the 112×112 template).
/// Not thread-safe: use one engine per thread.
/// </summary>
public sealed class FaceEngine : IDisposable
{
    public const string DetectorFile = "face_detection_yunet_2023mar.onnx";
    public const string RecognizerFile = "face_recognition_sface_2021dec.onnx";
    /// MiniFASNet anti-spoofing (Silent-Face-Anti-Spoofing, Apache 2.0): a real face vs a photo or a screen,
    /// from one picture, so no head turn is needed. Two crops of the face at different scales, averaged.
    public const string SpoofFileA = "antispoof_minifasnetv2_2.7_80x80.onnx", SpoofFileB = "antispoof_minifasnetv1se_4.0_80x80.onnx";

    static readonly Point2f[] Template =
    {
        new(38.2946f, 51.6963f), new(73.5318f, 51.5014f), new(56.0252f, 71.7366f),
        new(41.5493f, 92.3655f), new(70.7299f, 92.2041f),
    };

    readonly string _detectorPath;
    readonly Net _recognizer;
    readonly Net? _spoofA, _spoofB;
    FaceDetectorYN? _detector;
    Size _detectorSize;

    public FaceEngine(string modelDir)
    {
        _detectorPath = System.IO.Path.Combine(modelDir, DetectorFile);
        _recognizer = CvDnn.ReadNetFromOnnx(System.IO.Path.Combine(modelDir, RecognizerFile))
            ?? throw new InvalidOperationException("Couldn't load the face recognition model");
        // optional: without them the check falls back to the head turn
        try
        {
            string a = System.IO.Path.Combine(modelDir, SpoofFileA), b = System.IO.Path.Combine(modelDir, SpoofFileB);
            if (System.IO.File.Exists(a) && System.IO.File.Exists(b)) { _spoofA = CvDnn.ReadNetFromOnnx(a); _spoofB = CvDnn.ReadNetFromOnnx(b); }
        }
        catch (Exception ex) { FaceLog.Write(ex); _spoofA?.Dispose(); _spoofB?.Dispose(); _spoofA = _spoofB = null; }
    }

    public bool CanCheckLiveness => _spoofA != null && _spoofB != null;

    /// <summary>
    /// How sure the anti-spoofing models are that this is a real face (0–1), or −1 when they aren't available.
    /// Must be given the camera's own picture: brightening it first makes real faces score lower.
    /// Matches the reference: BGR crop at 2.7× and 4× the face box, 80×80, raw 0–255 values, softmax, class 1 = real.
    /// </summary>
    public double Liveness(Mat bgr, DetectedFace f)
    {
        if (_spoofA == null || _spoofB == null) return -1;
        return (Real(_spoofA, bgr, f.Box, 2.7) + Real(_spoofB, bgr, f.Box, 4.0)) / 2;
    }

    static double Real(Net net, Mat bgr, Rect2f box, double scale)
    {
        var r = SpoofCrop(bgr.Cols, bgr.Rows, box, scale);
        using var roi = new Mat(bgr, r);
        using var patch = new Mat();
        Cv2.Resize(roi, patch, new Size(80, 80));
        using var blob = CvDnn.BlobFromImage(patch, 1.0, new Size(80, 80), new Scalar(0, 0, 0), swapRB: false, crop: false);
        net.SetInput(blob);
        using var o = net.Forward();
        float l0 = o.At<float>(0, 0), l1 = o.At<float>(0, 1), l2 = o.At<float>(0, 2);
        float m = MathF.Max(l0, MathF.Max(l1, l2));
        double e0 = Math.Exp(l0 - m), e1 = Math.Exp(l1 - m), e2 = Math.Exp(l2 - m);
        return e1 / (e0 + e1 + e2);
    }

    /// The reference CropImage._get_new_box: the face box grown by scale (as far as the picture allows), centred,
    /// then shifted back inside the picture. Inclusive pixel bounds, like the reference's slice [top:bottom+1].
    public static Rect SpoofCrop(int srcW, int srcH, Rect2f box, double scale)
    {
        // whole pixels, like the reference's int(x), int(y), int(w), int(h)
        int bx = (int)box.X, by = (int)box.Y;
        double bw = Math.Max(1, (int)box.Width), bh = Math.Max(1, (int)box.Height);
        scale = Math.Min((srcH - 1) / bh, Math.Min((srcW - 1) / bw, scale));
        double nw = bw * scale, nh = bh * scale, cx = bw / 2 + bx, cy = bh / 2 + by;
        double l = cx - nw / 2, t = cy - nh / 2, r = cx + nw / 2, b = cy + nh / 2;
        if (l < 0) { r -= l; l = 0; }
        if (t < 0) { b -= t; t = 0; }
        if (r > srcW - 1) { l -= r - srcW + 1; r = srcW - 1; }
        if (b > srcH - 1) { t -= b - srcH + 1; b = srcH - 1; }
        int x0 = Math.Max(0, (int)l), y0 = Math.Max(0, (int)t), x1 = Math.Min(srcW - 1, (int)r), y1 = Math.Min(srcH - 1, (int)b); // int() truncates toward zero, as in Python
        return new Rect(x0, y0, Math.Max(1, x1 - x0 + 1), Math.Max(1, y1 - y0 + 1));
    }

    /// <summary>Average brightness (0–255) of the face, from the camera's own picture.</summary>
    public static double FaceLight(Mat bgr, DetectedFace f)
    {
        var r = new Rect((int)Math.Max(0, f.Box.X), (int)Math.Max(0, f.Box.Y), 0, 0);
        r.Width = (int)Math.Min(bgr.Cols - r.X, Math.Max(1, f.Box.Width));
        r.Height = (int)Math.Min(bgr.Rows - r.Y, Math.Max(1, f.Box.Height));
        if (r.Width <= 0 || r.Height <= 0) return 0;
        using var roi = new Mat(bgr, r);
        var m = Cv2.Mean(roi);
        return 0.114 * m.Val0 + 0.587 * m.Val1 + 0.299 * m.Val2;
    }

    /// <summary>Average brightness (0–255) of a whole picture, from a small copy.</summary>
    public static double Light(Mat bgr)
    {
        using var small = new Mat();
        Cv2.Resize(bgr, small, new Size(80, 60), 0, 0, InterpolationFlags.Area);
        var m = Cv2.Mean(small);
        return 0.114 * m.Val0 + 0.587 * m.Val1 + 0.299 * m.Val2;
    }

    /// <summary>
    /// Low light: brightens the luminance with a gamma curve chosen from how dark the picture is, then evens it out
    /// with CLAHE. For finding and recognising faces only (it helps recognition in dim light), never for the
    /// anti-spoofing check. Returns false (and leaves dst alone) when the picture is bright enough already.
    /// </summary>
    public static bool Brighten(Mat bgr, Mat dst, double light)
    {
        if (light >= 90) return false;
        double g = Math.Clamp(Math.Log(110 / 255.0) / Math.Log(Math.Max(light, 4) / 255.0), 0.35, 1.0);
        var lut = new byte[256];
        for (int i = 0; i < 256; i++) lut[i] = (byte)Math.Round(Math.Pow(i / 255.0, g) * 255);
        using var ycc = new Mat();
        Cv2.CvtColor(bgr, ycc, ColorConversionCodes.BGR2YCrCb);
        var ch = Cv2.Split(ycc);
        try
        {
            using var lutMat = Mat.FromArray(lut);
            Cv2.LUT(ch[0], lutMat, ch[0]);
            using var clahe = Cv2.CreateCLAHE(2.0, new Size(8, 8));
            clahe.Apply(ch[0], ch[0]);
            Cv2.Merge(ch, ycc);
            Cv2.CvtColor(ycc, dst, ColorConversionCodes.YCrCb2BGR);
        }
        finally { foreach (var c in ch) c.Dispose(); }
        return true;
    }

    /// <summary>Faces in a BGR frame, largest first. Runs on a ≤640 px copy for speed.</summary>
    public List<DetectedFace> Detect(Mat bgr, float minScore = 0.9f)
    {
        var list = new List<DetectedFace>();
        double scale = bgr.Width > 640 ? 640.0 / bgr.Width : 1.0;
        using var small = scale < 1 ? bgr.Resize(new Size(Math.Round(bgr.Width * scale), Math.Round(bgr.Height * scale))) : bgr.Clone();
        if (_detector == null || _detectorSize != small.Size())
        {
            _detector?.Dispose();
            _detectorSize = small.Size();
            _detector = FaceDetectorYN.Create(_detectorPath, "", _detectorSize, minScore, 0.3f, 20, 0, 0);
        }
        using var faces = new Mat();
        _detector.Detect(small, faces);
        float inv = (float)(1 / scale);
        for (int i = 0; i < faces.Rows; i++)
        {
            float G(int c) => faces.At<float>(i, c);
            if (G(14) < minScore) continue;
            var lm = new Point2f[5];
            for (int k = 0; k < 5; k++) lm[k] = new Point2f(G(4 + 2 * k) * inv, G(5 + 2 * k) * inv);
            list.Add(new DetectedFace(new Rect2f(G(0) * inv, G(1) * inv, G(2) * inv, G(3) * inv), lm, G(14)));
        }
        list.Sort((a, b) => (b.Box.Width * b.Box.Height).CompareTo(a.Box.Width * a.Box.Height));
        return list;
    }

    /// <summary>L2-normalised 128-d identity embedding.</summary>
    public float[] Embed(Mat bgr, DetectedFace f)
    {
        using var m = Similarity(f.Landmarks, Template);
        using var aligned = new Mat();
        Cv2.WarpAffine(bgr, aligned, m, new Size(112, 112));
        using var blob = CvDnn.BlobFromImage(aligned, 1.0, new Size(112, 112), new Scalar(0, 0, 0), swapRB: true, crop: false);
        _recognizer.SetInput(blob);
        using var output = _recognizer.Forward();
        var v = new float[output.Total()];
        Marshal.Copy(output.Data, v, 0, v.Length);
        double n = 0; foreach (var x in v) n += x * x;
        n = Math.Sqrt(n);
        for (int i = 0; i < v.Length; i++) v[i] = (float)(v[i] / n);
        return v;
    }

    public static double Cosine(float[] a, float[] b)
    {
        double d = 0;
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++) d += a[i] * b[i];
        return d;
    }

    /// <summary>Head turn: + when the nose moves toward image-right, − toward image-left. ~0 facing the camera.</summary>
    public static double Yaw(DetectedFace f) => (f.Nose.X - (f.LeftEye.X + f.RightEye.X) / 2) / f.EyeDistance;

    /// Least-squares similarity transform (rotation + uniform scale + translation) mapping src onto dst.
    static Mat Similarity(Point2f[] src, Point2f[] dst)
    {
        int n = src.Length;
        double sx = 0, sy = 0, dx = 0, dy = 0;
        for (int i = 0; i < n; i++) { sx += src[i].X; sy += src[i].Y; dx += dst[i].X; dy += dst[i].Y; }
        sx /= n; sy /= n; dx /= n; dy /= n;
        double a = 0, b = 0, norm = 0;
        for (int i = 0; i < n; i++)
        {
            double px = src[i].X - sx, py = src[i].Y - sy, qx = dst[i].X - dx, qy = dst[i].Y - dy;
            a += px * qx + py * qy;
            b += px * qy - py * qx;
            norm += px * px + py * py;
        }
        double c = a / norm, s = b / norm;
        double tx = dx - (c * sx - s * sy), ty = dy - (s * sx + c * sy);
        var m = new Mat(2, 3, MatType.CV_64FC1);
        m.Set(0, 0, c); m.Set(0, 1, -s); m.Set(0, 2, tx);
        m.Set(1, 0, s); m.Set(1, 1, c); m.Set(1, 2, ty);
        return m;
    }

    public void Dispose() { _detector?.Dispose(); _recognizer.Dispose(); _spoofA?.Dispose(); _spoofB?.Dispose(); }
}
