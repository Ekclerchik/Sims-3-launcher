using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace TS3Fix
{
    // Smooth anti-aliased rounded corners (like border-radius in CSS).
    // A clipped Region gives jagged edges; drawing the path ourselves keeps
    // corners clean at any DPI. Text stays sharp via TextRenderer.
    internal static class RoundedUi
    {
        public static GraphicsPath Path(Rectangle bounds, int radius)
        {
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal class SoftButton : Button
    {
        public Color BorderColor { get; set; }
        public Color HoverBackColor { get; set; }
        public Color PressedBackColor { get; set; }
        public int CornerRadius { get; set; }
        public Image InfoImage { get; set; }

        private bool hover;
        private bool pressed;

        public SoftButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            FlatStyle = FlatStyle.Flat;
            CornerRadius = 10;
            BorderColor = Color.FromArgb(216, 221, 228);
            HoverBackColor = Color.Empty;
            PressedBackColor = Color.Empty;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hover = true; Invalidate(); base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = false; pressed = false; Invalidate(); base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) pressed = true;
            Invalidate(); base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false; Invalidate(); base.OnMouseUp(e);
        }

        private static Color Shift(Color c, int delta)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, c.R + delta)),
                                  Math.Max(0, Math.Min(255, c.G + delta)),
                                  Math.Max(0, Math.Min(255, c.B + delta)));
        }

        // Without this the double-buffered corners stay black: the buffer is
        // never erased outside the rounded path. Painting the parent colour
        // first makes the anti-aliased edge blend into the card, not into black.
        private Color ParentBackColor()
        {
            Control p = Parent;
            while (p != null)
            {
                if (p.BackColor != Color.Transparent) return p.BackColor;
                p = p.Parent;
            }
            return Color.FromArgb(30, 33, 38);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush bg = new SolidBrush(ParentBackColor()))
                g.FillRectangle(bg, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color fill = Enabled ? BackColor : Shift(BackColor, 18);
            if (Enabled && hover)
            {
                if (HoverBackColor != Color.Empty) fill = HoverBackColor;
                else fill = (fill.R + fill.G + fill.B > 360) ? Shift(fill, -12) : Shift(fill, 10);
            }
            if (Enabled && pressed)
            {
                if (PressedBackColor != Color.Empty) fill = PressedBackColor;
                else fill = Shift(fill, -18);
            }

            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = RoundedUi.Path(r, CornerRadius))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                g.FillPath(brush, path);
                using (Pen pen = new Pen(Enabled ? BorderColor : Shift(BorderColor, 14)))
                    g.DrawPath(pen, path);
            }

            Rectangle tr = new Rectangle(Padding.Left, Padding.Top,
                Math.Max(1, Width - Padding.Left - Padding.Right),
                Math.Max(1, Height - Padding.Top - Padding.Bottom));

            if (InfoImage != null)
            {
                int s = Math.Max(12, Math.Min(18, Height - 8));
                Rectangle ir = new Rectangle(Width - s - 8, (Height - s) / 2, s, s);
                // Default GDI+ interpolation makes a 192px icon look noisy when
                // squeezed into 18px. Bicubic downsampling keeps it clean.
                InterpolationMode oldInterp = g.InterpolationMode;
                PixelOffsetMode oldOffset = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(InfoImage, ir, 0, 0, InfoImage.Width, InfoImage.Height, GraphicsUnit.Pixel);
                g.InterpolationMode = oldInterp;
                g.PixelOffsetMode = oldOffset;
                tr.Width = Math.Max(1, tr.Width - (s + 12));
            }

            TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if ((TextAlign & (ContentAlignment.MiddleLeft | ContentAlignment.TopLeft | ContentAlignment.BottomLeft)) != 0)
                flags |= TextFormatFlags.Left;
            else
                flags |= TextFormatFlags.HorizontalCenter;
            Color text = Enabled ? ForeColor : Color.FromArgb(150, 150, 156);
            TextRenderer.DrawText(g, Text, Font, tr, text, flags);

            if (Enabled && Focused)
            {
                Rectangle fr = new Rectangle(3, 3, Width - 7, Height - 7);
                if (fr.Width > 2 && fr.Height > 2)
                    using (GraphicsPath fp = RoundedUi.Path(fr, Math.Max(2, CornerRadius - 3)))
                    using (Pen p = new Pen(text) { DashStyle = DashStyle.Dot })
                        g.DrawPath(p, fp);
            }
        }
    }
}
