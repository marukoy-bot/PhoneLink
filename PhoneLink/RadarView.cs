using Microsoft.Maui.Graphics;
using System.Collections.Generic;
using System.Linq;

namespace PhoneLink;

public class RadarView : GraphicsView
{
    private readonly RadarDrawable _drawable;

    public RadarView()
    {
        _drawable = new RadarDrawable();
        Drawable = _drawable;
    }

    public void AddDataPoint(double angle, double distance)
    {
        _drawable.AddDataPoint(angle, distance);
        Invalidate();
    }

    public void ClearData()
    {
        _drawable.ClearData();
        Invalidate();
    }
}

public class RadarDrawable : IDrawable
{
    private readonly List<RadarPoint> _dataPoints = new();
    private readonly object _lock = new();
    private const int MaxPoints = 100;
    private const double ConnectionThreshold = 10.0; // cm
    private const double MaxDistance = 200.0; // cm max range

    public void AddDataPoint(double angle, double distance)
    {
        lock (_lock)
        {
            // Keep only recent points
            if (_dataPoints.Count >= MaxPoints)
            {
                _dataPoints.RemoveAt(0);
            }

            // Fade old points
            foreach (var point in _dataPoints)
            {
                point.Alpha *= 0.95f;
            }

            // Add new point
            _dataPoints.Add(new RadarPoint
            {
                Angle = angle,
                Distance = distance,
                Alpha = 1.0f,
                Timestamp = DateTime.Now
            });

            // Remove very old points
            _dataPoints.RemoveAll(p => p.Alpha < 0.1f ||
                                      (DateTime.Now - p.Timestamp).TotalSeconds > 10);
        }
    }

    public void ClearData()
    {
        lock (_lock)
        {
            _dataPoints.Clear();
        }
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.FillColor = Color.FromArgb("#0a0a0a");
        canvas.FillRectangle(dirtyRect);

        float centerX = dirtyRect.Width / 2;
        float centerY = dirtyRect.Height / 2;
        float maxRadius = Math.Min(dirtyRect.Width, dirtyRect.Height) / 2 - 40;

        // Draw radar circles (range rings)
        canvas.StrokeColor = Color.FromArgb("#00ff00");
        canvas.StrokeSize = 1;
        canvas.Alpha = 0.3f;

        for (int i = 1; i <= 4; i++)
        {
            float radius = (maxRadius / 4) * i;
            canvas.DrawCircle(centerX, centerY, radius);

            // Draw distance labels at top
            canvas.FontSize = 10;
            canvas.FontColor = Color.FromArgb("#00ff00");
            float labelDist = (float)(MaxDistance / 4 * i);
            string label = $"{labelDist:F0} cm";
            canvas.DrawString(label, centerX + 5, centerY - radius, HorizontalAlignment.Left);
        }

        // Draw angle lines (every 30 degrees for full 360)
        canvas.Alpha = 0.3f;
        for (int angle = 0; angle < 360; angle += 30)
        {
            double radians = (angle - 90) * Math.PI / 180.0;
            float x = centerX + (float)(Math.Cos(radians) * maxRadius);
            float y = centerY + (float)(Math.Sin(radians) * maxRadius);
            canvas.DrawLine(centerX, centerY, x, y);
        }

        // Draw cardinal direction labels
        canvas.Alpha = 1.0f;
        canvas.FontSize = 12;
        canvas.FontColor = Color.FromArgb("#ffffff");
        canvas.DrawString("0°", centerX, centerY - maxRadius - 15, HorizontalAlignment.Center);
        canvas.DrawString("90°", centerX + maxRadius + 10, centerY, HorizontalAlignment.Left);
        canvas.DrawString("180°", centerX, centerY + maxRadius + 15, HorizontalAlignment.Center);
        canvas.DrawString("270°", centerX - maxRadius - 25, centerY, HorizontalAlignment.Left);

        // Draw sweep line (optional - shows current angle)
        canvas.Alpha = 0.5f;
        canvas.StrokeColor = Color.FromArgb("#00ff00");
        canvas.StrokeSize = 2;

        lock (_lock)
        {
            if (_dataPoints.Count > 0)
            {
                var lastPoint = _dataPoints.Last();
                double sweepRadians = (lastPoint.Angle - 90) * Math.PI / 180.0;
                float sweepX = centerX + (float)(Math.Cos(sweepRadians) * maxRadius);
                float sweepY = centerY + (float)(Math.Sin(sweepRadians) * maxRadius);
                canvas.DrawLine(centerX, centerY, sweepX, sweepY);
            }
        }

        // Draw data points
        lock (_lock)
        {
            // Draw connecting lines between nearby points
            canvas.StrokeSize = 2;
            for (int i = 0; i < _dataPoints.Count - 1; i++)
            {
                var p1 = _dataPoints[i];
                var p2 = _dataPoints[i + 1];

                // Connect if distances are similar and angles are adjacent
                double distDiff = Math.Abs(p1.Distance - p2.Distance);
                double angleDiff = Math.Abs(p1.Angle - p2.Angle);

                if (distDiff <= ConnectionThreshold && angleDiff < 10)
                {
                    var point1 = GetCanvasPoint(p1, centerX, centerY, maxRadius);
                    var point2 = GetCanvasPoint(p2, centerX, centerY, maxRadius);

                    float avgAlpha = (p1.Alpha + p2.Alpha) / 2;
                    canvas.Alpha = avgAlpha * 0.6f;
                    canvas.StrokeColor = Color.FromArgb("#ff0000");
                    canvas.DrawLine(point1.X, point1.Y, point2.X, point2.Y);
                }
            }

            // Draw dots
            foreach (var point in _dataPoints)
            {
                var canvasPoint = GetCanvasPoint(point, centerX, centerY, maxRadius);

                // Draw glow effect
                canvas.Alpha = point.Alpha * 0.3f;
                canvas.FillColor = Color.FromArgb("#ff0000");
                canvas.FillCircle(canvasPoint.X, canvasPoint.Y, 6);

                // Draw bright center
                canvas.Alpha = point.Alpha;
                canvas.FillColor = Color.FromArgb("#ff0000");
                canvas.FillCircle(canvasPoint.X, canvasPoint.Y, 3);
            }
        }

        // Draw title
        canvas.Alpha = 1.0f;
        canvas.FontSize = 16;
        canvas.FontColor = Color.FromArgb("#ffffff");
        canvas.DrawString("Radar Display", centerX, 30, HorizontalAlignment.Center);

        // Draw center point
        canvas.FillColor = Color.FromArgb("#00ff00");
        canvas.FillCircle(centerX, centerY, 4);
    }

    private PointF GetCanvasPoint(RadarPoint point, float centerX, float centerY, float maxRadius)
    {
        // Normalize distance to radius
        float radius = (float)(point.Distance / MaxDistance * maxRadius);

        // Convert angle to radians (0° is up, clockwise)
        // Subtract 90 to make 0° point up
        double radians = (point.Angle - 90) * Math.PI / 180.0;

        float x = centerX + (float)(Math.Cos(radians) * radius);
        float y = centerY + (float)(Math.Sin(radians) * radius);

        return new PointF(x, y);
    }

    private class RadarPoint
    {
        public double Angle { get; set; }
        public double Distance { get; set; }
        public float Alpha { get; set; }
        public DateTime Timestamp { get; set; }
    }
}