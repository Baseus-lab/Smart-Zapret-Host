using System.Drawing;using System.Drawing.Drawing2D;using System.Windows.Forms;
namespace SmartZapretHost {
class DarkTrayRenderer : ToolStripProfessionalRenderer {
protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { using (var b = new SolidBrush(Color.FromArgb(22, 26, 36))) e.Graphics.FillRectangle(b, e.AffectedBounds); }
protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { using (var p = new Pen(Color.FromArgb(55, 68, 92))) e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1); }
protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) { e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; if (e.Item.Selected) using (var b = new SolidBrush(Color.FromArgb(40, 62, 88))) e.Graphics.FillRectangle(b, 4, 2, e.Item.Width - 8, e.Item.Height - 4); }
protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.Item.ForeColor = e.Item.Selected ? Color.FromArgb(56, 189, 248) : Color.FromArgb(235, 240, 248); base.OnRenderItemText(e); }
protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) { using (var p = new Pen(Color.FromArgb(42, 50, 68))) e.Graphics.DrawLine(p, 10, e.Item.Height / 2, e.Item.Width - 10, e.Item.Height / 2); }
}}
