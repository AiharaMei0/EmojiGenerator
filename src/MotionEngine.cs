using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal interface IMotionControl
    {
        bool AdvanceMotion(float dtSeconds, long nowMs);
    }

    internal interface IAmbientSurface
    {
        void InvalidateAmbientMargins();
    }

    internal sealed class MotionEngine : IMessageFilter, IDisposable
    {
        private const int WmMouseMove = 0x0200;
        private const int WmLButtonDown = 0x0201;
        private const int WmLButtonUp = 0x0202;
        private const int MkLButton = 0x0001;

        // 10ms stays below Windows' default 15.625ms tick so WM_TIMER runs at ~64fps
        // without modifying global system timer resolution.
        private const int ActiveIntervalMs = 10;
        private const int IdleIntervalMs = 100;
        private const int RippleLifeMs = 700;
        private const int ReducedPulseLifeMs = 220;
        private const int WakeLifeMs = 360;
        private const int WaveRingSteps = 40;

        private static readonly float[] WaveCos;
        private static readonly float[] WaveSin;
        private static readonly float[] WaveTheta;

        static MotionEngine()
        {
            WaveCos = new float[WaveRingSteps];
            WaveSin = new float[WaveRingSteps];
            WaveTheta = new float[WaveRingSteps];
            for (int k = 0; k < WaveRingSteps; k++)
            {
                float th = (float)(k * Math.PI * 2.0 / WaveRingSteps);
                WaveTheta[k] = th;
                WaveCos[k] = (float)Math.Cos(th);
                WaveSin[k] = (float)Math.Sin(th);
            }
        }

        private sealed class InkRipple
        {
            internal float X;
            internal float Y;
            internal long BornMs;
            internal int LifeMs;
            internal float MaxRadius;
            internal float Strength;
            internal float Seed;
            internal bool StaticPulse;
            internal Rectangle LastBounds;
        }

        private sealed class WakePoint
        {
            internal float X;
            internal float Y;
            internal int Stroke;
            internal long BornMs;
            internal int LifeMs;
            internal Rectangle LastBounds;
        }

        private readonly Form owner;
        private readonly Timer timer = new Timer { Interval = IdleIntervalMs };
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly List<InkRipple> ripples = new List<InkRipple>();
        private readonly List<WakePoint> wakePoints = new List<WakePoint>();
        private readonly List<Control> overlayTargets = new List<Control>();
        private readonly List<Control> fieldTargets = new List<Control>();
        private readonly List<IMotionControl> animatedControls = new List<IMotionControl>();
        private readonly List<Rectangle> pendingClearRects = new List<Rectangle>();
        private readonly List<Rectangle> frameDirtyRects = new List<Rectangle>();
        private readonly Random rng = new Random();

        private bool filterAttached;
        private bool pointerDown;
        private int currentStroke;
        private bool activeMode;
        private float lastWakeX;
        private float lastWakeY;
        private long lastWakeMs;
        private long lastTickMs;
        private long lastAmbientMs;
        private float fieldPhase;
        private bool disposed;
        private float scaleFactor = 1f;

        // Reusable geometry & GDI caches to eliminate per-frame allocations
        private readonly PointF[] waveRingPts = new PointF[WaveRingSteps];
        private PointF[] contourBuf = new PointF[48];
        private SolidBrush cachedPaperBrush;
        private Color cachedPaperColor = Color.Empty;
        private Pen cachedContourPen;
        private int cachedContourAlpha = -1;
        private float cachedContourWidth = -1f;

        // Pre-rendered antialiased dot sprites (10 intensity/size levels) for ultra-fast ambient drawing
        private const int SpriteLevels = 10;
        private Bitmap[] dotSprites;
        private int spriteSize;
        private float spriteScale = -1f;

        // Cached alpha-bucketed solid brushes for wave micro-particles
        private readonly SolidBrush[] inkAlphaBrushes = new SolidBrush[24];

        internal float ScaleFactor
        {
            get { return scaleFactor; }
            set
            {
                float next = Math.Max(0.75f, value);
                if (Math.Abs(scaleFactor - next) < 0.01f) return;
                scaleFactor = next;
                RebuildDotSprites();
            }
        }

        internal MotionEngine(Form ownerForm)
        {
            owner = ownerForm;
            for (int i = 0; i < inkAlphaBrushes.Length; i++)
            {
                int alpha = Math.Max(6, Math.Min(255, (i + 1) * 6));
                inkAlphaBrushes[i] = new SolidBrush(Color.FromArgb(alpha, Theme.Ink));
            }
            RebuildDotSprites();

            timer.Tick += OnTick;
            owner.HandleCreated += OnOwnerStateChanged;
            owner.VisibleChanged += OnOwnerStateChanged;
            owner.Resize += OnOwnerStateChanged;
            owner.Deactivate += OnOwnerDeactivate;

            Application.AddMessageFilter(this);
            filterAttached = true;
            UpdateTimerRunning();
        }

        internal long NowMs
        {
            get { return clock.ElapsedMilliseconds; }
        }

        internal bool HasActiveWaves
        {
            get { return ripples.Count > 0 || wakePoints.Count > 0; }
        }

        internal bool IsTimerRunning
        {
            get { return timer.Enabled; }
        }

        internal int CurrentTimerInterval
        {
            get { return timer.Interval; }
        }

        internal void RegisterOverlayTarget(Control control)
        {
            if (control != null && !overlayTargets.Contains(control))
                overlayTargets.Add(control);
        }

        internal void RegisterFieldTarget(Control control)
        {
            if (control != null && !fieldTargets.Contains(control))
                fieldTargets.Add(control);
            RegisterOverlayTarget(control);
        }

        internal void RegisterAnimated(IMotionControl control)
        {
            if (control != null && !animatedControls.Contains(control))
                animatedControls.Add(control);
        }

        internal void RequestAnimationFrame()
        {
            if (disposed || owner.IsDisposed) return;
            if (!owner.Visible || owner.WindowState == FormWindowState.Minimized) return;

            long now = clock.ElapsedMilliseconds;
            if (!activeMode)
            {
                activeMode = true;
                // Reset tick clock on idle->active transition so the first active frame never
                // absorbs an 80ms idle gap as a giant dt jump.
                lastTickMs = now;
            }
            if (timer.Interval != ActiveIntervalMs)
                timer.Interval = ActiveIntervalMs;
            if (!timer.Enabled)
            {
                lastTickMs = now;
                timer.Start();
            }
        }

        internal void TriggerRippleAtControl(Control control, float strength)
        {
            if (control == null || control.IsDisposed || !control.IsHandleCreated || !owner.IsHandleCreated) return;
            Point centerScreen = control.PointToScreen(new Point(control.Width / 2, control.Height / 2));
            Point formPt = owner.PointToClient(centerScreen);
            AddRipple(formPt.X, formPt.Y, strength);
        }

        internal void TriggerRippleAtFormPoint(float x, float y, float strength)
        {
            AddRipple(x, y, strength);
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (disposed || owner.IsDisposed || !owner.IsHandleCreated || !owner.Visible)
                return false;

            if (m.Msg != WmLButtonDown && m.Msg != WmMouseMove && m.Msg != WmLButtonUp)
                return false;

            Control target = Control.FromHandle(m.HWnd);
            if (target == null) return false;
            Form targetForm = target.FindForm();
            if (targetForm != owner) return false;

            Point screenPt = target.PointToScreen(DecodePoint(m.LParam));
            Point formPt = owner.PointToClient(screenPt);

            if (m.Msg == WmLButtonDown)
            {
                pointerDown = true;
                currentStroke++;
                lastWakeX = formPt.X;
                lastWakeY = formPt.Y;
                lastWakeMs = clock.ElapsedMilliseconds;
                AddRipple(formPt.X, formPt.Y, 1f);
            }
            else if (m.Msg == WmMouseMove)
            {
                bool buttonHeld = (m.WParam.ToInt64() & MkLButton) != 0;
                if (!buttonHeld)
                {
                    pointerDown = false;
                }
                else if (pointerDown && !MotionSettings.ReducedMotion)
                {
                    long now = clock.ElapsedMilliseconds;
                    float dx = formPt.X - lastWakeX;
                    float dy = formPt.Y - lastWakeY;
                    float threshold = Math.Max(7f, 8.5f * scaleFactor);
                    if (dx * dx + dy * dy >= threshold * threshold && now - lastWakeMs >= 10)
                    {
                        AddWakePoint(formPt.X, formPt.Y, now);
                        lastWakeX = formPt.X;
                        lastWakeY = formPt.Y;
                        lastWakeMs = now;
                    }
                }
            }
            else if (m.Msg == WmLButtonUp)
            {
                pointerDown = false;
            }

            // Strictly decorative: NEVER intercept or swallow mouse events.
            return false;
        }

        private static Point DecodePoint(IntPtr lParam)
        {
            int raw = unchecked((int)lParam.ToInt64());
            int x = (short)(raw & 0xFFFF);
            int y = (short)((raw >> 16) & 0xFFFF);
            return new Point(x, y);
        }

        private Rectangle ComputeRippleBounds(InkRipple rp, long now)
        {
            long age = now - rp.BornMs;
            if (age < 0) age = 0;
            float p = Math.Min(1f, age / (float)rp.LifeMs);
            float curR;
            if (rp.StaticPulse)
            {
                curR = (11f + p * 6f) * scaleFactor + 5f * scaleFactor;
            }
            else
            {
                float easeR = 1f - (float)Math.Pow(1f - p, 2.65);
                float r1 = 5f * scaleFactor + rp.MaxRadius * easeR;
                curR = r1 * 1.14f + 8f * scaleFactor;
            }
            int pad = (int)Math.Ceiling(curR);
            return new Rectangle((int)Math.Floor(rp.X) - pad, (int)Math.Floor(rp.Y) - pad, pad * 2 + 1, pad * 2 + 1);
        }

        private Rectangle ComputeWakePointBounds(WakePoint wp)
        {
            // 方圆 28 DIP 的网点都会折射，再留出网点偏移和半径。
            int pad = (int)Math.Ceiling(36f * scaleFactor);
            return new Rectangle((int)Math.Floor(wp.X) - pad, (int)Math.Floor(wp.Y) - pad, pad * 2 + 1, pad * 2 + 1);
        }

        private PointF WakeJoin(WakePoint point, int neighborIndex)
        {
            if (neighborIndex >= 0 && neighborIndex < wakePoints.Count)
            {
                WakePoint neighbor = wakePoints[neighborIndex];
                float dx = neighbor.X - point.X;
                float dy = neighbor.Y - point.Y;
                float maxJump = 92f * scaleFactor;
                if (neighbor.Stroke == point.Stroke && dx * dx + dy * dy <= maxJump * maxJump)
                    return new PointF((point.X + neighbor.X) * .5f, (point.Y + neighbor.Y) * .5f);
            }
            return new PointF(point.X, point.Y);
        }

        private Rectangle WakeSpan(int index, out PointF start, out PointF end)
        {
            WakePoint point = wakePoints[index];
            start = WakeJoin(point, index - 1);
            end = WakeJoin(point, index + 1);
            int pad = (int)Math.Ceiling(3f * scaleFactor);
            Rectangle joins = Rectangle.FromLTRB((int)Math.Floor(Math.Min(start.X, end.X)) - pad,
                (int)Math.Floor(Math.Min(start.Y, end.Y)) - pad, (int)Math.Ceiling(Math.Max(start.X, end.X)) + pad,
                (int)Math.Ceiling(Math.Max(start.Y, end.Y)) + pad);
            return Rectangle.Union(joins, ComputeWakePointBounds(point));
        }

        private void AddRipple(float x, float y, float strength)
        {
            long now = clock.ElapsedMilliseconds;
            bool reduced = MotionSettings.ReducedMotion;
            var rp = new InkRipple
            {
                X = x,
                Y = y,
                BornMs = now,
                LifeMs = reduced ? ReducedPulseLifeMs : RippleLifeMs,
                MaxRadius = (reduced ? 18f : 88f * strength) * scaleFactor,
                Strength = reduced ? 0.65f : strength,
                Seed = (float)(rng.NextDouble() * Math.PI * 2.0),
                StaticPulse = reduced
            };
            rp.LastBounds = ComputeRippleBounds(rp, now);
            ripples.Add(rp);
            if (ripples.Count > 12)
            {
                if (!ripples[0].LastBounds.IsEmpty) pendingClearRects.Add(ripples[0].LastBounds);
                ripples.RemoveAt(0);
            }
            // Immediate tiny local invalidation so click origin shows up without waiting a tick
            InvalidateWaveRectImmediate(rp.LastBounds);
            RequestAnimationFrame();
        }

        private void AddWakePoint(float x, float y, long now)
        {
            var wp = new WakePoint
            {
                X = x,
                Y = y,
                BornMs = now,
                Stroke = currentStroke,
                LifeMs = WakeLifeMs
            };
            wp.LastBounds = ComputeWakePointBounds(wp);
            wakePoints.Add(wp);
            if (wakePoints.Count > 24)
            {
                if (!wakePoints[0].LastBounds.IsEmpty) pendingClearRects.Add(wakePoints[0].LastBounds);
                wakePoints.RemoveAt(0);
            }
            RequestAnimationFrame();
        }

        private void InvalidateWaveRectImmediate(Rectangle formRect)
        {
            if (formRect.IsEmpty || disposed || owner.IsDisposed || !owner.IsHandleCreated) return;
            for (int i = 0; i < overlayTargets.Count; i++)
            {
                Control ctrl = overlayTargets[i];
                if (ctrl == null || ctrl.IsDisposed || !ctrl.Visible || !ctrl.IsHandleCreated) continue;
                Point origin = ControlOriginInForm(ctrl);
                var ctrlFormRect = new Rectangle(origin.X, origin.Y, ctrl.Width, ctrl.Height);
                if (!formRect.IntersectsWith(ctrlFormRect)) continue;
                var local = new Rectangle(formRect.X - origin.X, formRect.Y - origin.Y, formRect.Width, formRect.Height);
                local.Intersect(ctrl.ClientRectangle);
                if (!local.IsEmpty) ctrl.Invalidate(local);
            }
        }

        private void OnOwnerDeactivate(object sender, EventArgs e)
        {
            pointerDown = false;
        }

        private void OnOwnerStateChanged(object sender, EventArgs e)
        {
            UpdateTimerRunning();
        }

        internal void UpdateTimerRunning()
        {
            if (disposed || owner.IsDisposed) return;
            bool canRun = owner.IsHandleCreated && owner.Visible && owner.WindowState != FormWindowState.Minimized;
            if (!canRun)
            {
                timer.Stop();
                activeMode = false;
                pointerDown = false;
                return;
            }
            if (!MotionSettings.ReducedMotion || HasActiveWaves || activeMode)
            {
                bool shouldBeActive = activeMode || HasActiveWaves;
                timer.Interval = shouldBeActive ? ActiveIntervalMs : IdleIntervalMs;
                if (!timer.Enabled)
                {
                    lastTickMs = clock.ElapsedMilliseconds;
                    timer.Start();
                }
            }
            else
            {
                timer.Stop();
                activeMode = false;
            }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (disposed || owner.IsDisposed || !owner.Visible || owner.WindowState == FormWindowState.Minimized)
            {
                timer.Stop();
                activeMode = false;
                return;
            }

            long now = clock.ElapsedMilliseconds;
            float rawDt = lastTickMs > 0 ? Math.Max(0.001f, (now - lastTickMs) / 1000f) : 0.016f;
            lastTickMs = now;
            // Clamp interactive dt so momentary OS hiccups never teleport spring/hover curves
            float activeDt = Math.Min(0.040f, rawDt);

            bool reduced = MotionSettings.ReducedMotion;
            if (!reduced)
            {
                fieldPhase += Math.Min(0.15f, rawDt);
            }

            PruneExpired(now);

            // 1. Advance registered control animations (rings, hover/press damping, drag make-way & auto-scroll)
            bool anyControlAnimating = false;
            for (int i = 0; i < animatedControls.Count; i++)
            {
                if (animatedControls[i].AdvanceMotion(activeDt, now))
                    anyControlAnimating = true;
            }

            // 2. Collect INDEPENDENT per-ripple & per-wake dirty rects (never union across distant clicks!)
            frameDirtyRects.Clear();
            for (int i = 0; i < pendingClearRects.Count; i++)
            {
                if (!pendingClearRects[i].IsEmpty)
                    AddMergedDirtyRect(frameDirtyRects, pendingClearRects[i]);
            }
            pendingClearRects.Clear();

            for (int i = 0; i < ripples.Count; i++)
            {
                InkRipple rp = ripples[i];
                Rectangle cur = ComputeRippleBounds(rp, now);
                Rectangle dirty = rp.LastBounds.IsEmpty ? cur : Rectangle.Union(rp.LastBounds, cur);
                rp.LastBounds = cur;
                if (!dirty.IsEmpty) AddMergedDirtyRect(frameDirtyRects, dirty);
            }

            if (wakePoints.Count > 0)
            {
                for (int i = 0; i < wakePoints.Count; i++)
                {
                    WakePoint wp = wakePoints[i];
                    PointF start, end;
                    Rectangle cur = WakeSpan(i, out start, out end);
                    Rectangle dirty = wp.LastBounds.IsEmpty ? cur : Rectangle.Union(wp.LastBounds, cur);
                    wp.LastBounds = cur;
                    if (!dirty.IsEmpty) AddMergedDirtyRect(frameDirtyRects, dirty);
                }
            }

            bool interactiveActive = anyControlAnimating || HasActiveWaves || frameDirtyRects.Count > 0;

            // 3. Calm margin-only invalidation for ambient breathing paper/halftone margins
            bool invalidateAmbient = !reduced && (now - lastAmbientMs >= IdleIntervalMs - 8);
            if (invalidateAmbient)
            {
                lastAmbientMs = now;
                for (int i = 0; i < fieldTargets.Count; i++)
                {
                    Control ctrl = fieldTargets[i];
                    if (ctrl == null || ctrl.IsDisposed || !ctrl.Visible) continue;
                    var surface = ctrl as IAmbientSurface;
                    if (surface != null) surface.InvalidateAmbientMargins();
                    else ctrl.Invalidate();
                }
            }

            // 4. Selectively invalidate ONLY local rects intersecting independent wave dirty regions
            if (frameDirtyRects.Count > 0)
            {
                for (int i = 0; i < overlayTargets.Count; i++)
                {
                    Control ctrl = overlayTargets[i];
                    if (ctrl == null || ctrl.IsDisposed || !ctrl.Visible || !ctrl.IsHandleCreated) continue;
                    Point origin = ControlOriginInForm(ctrl);
                    var ctrlFormRect = new Rectangle(origin.X, origin.Y, ctrl.Width, ctrl.Height);
                    for (int r = 0; r < frameDirtyRects.Count; r++)
                    {
                        Rectangle dr = frameDirtyRects[r];
                        if (!dr.IntersectsWith(ctrlFormRect)) continue;
                        var local = new Rectangle(dr.X - origin.X, dr.Y - origin.Y, dr.Width, dr.Height);
                        local.Intersect(ctrl.ClientRectangle);
                        if (!local.IsEmpty) ctrl.Invalidate(local);
                    }
                }
            }

            // 5. Dynamic frame pacing: ~64fps during active motion, calm low-CPU breathing when idle
            if (reduced && !interactiveActive)
            {
                activeMode = false;
                timer.Stop();
            }
            else
            {
                activeMode = interactiveActive;
                int desiredInterval = interactiveActive ? ActiveIntervalMs : IdleIntervalMs;
                if (timer.Interval != desiredInterval)
                    timer.Interval = desiredInterval;
            }
        }

        // Only merge dirty rects that actually overlap (or nearly touch) so nearby ripples stay compact
        // while distant clicks NEVER coalesce into a full-window invalidation!
        private static void AddMergedDirtyRect(List<Rectangle> list, Rectangle rect)
        {
            for (int i = 0; i < list.Count; i++)
            {
                Rectangle existing = list[i];
                Rectangle padded = Rectangle.Inflate(existing, 6, 6);
                if (padded.IntersectsWith(rect))
                {
                    list[i] = Rectangle.Union(existing, rect);
                    return;
                }
            }
            list.Add(rect);
        }

        private void PruneExpired(long now)
        {
            for (int i = ripples.Count - 1; i >= 0; i--)
            {
                if (now - ripples[i].BornMs > ripples[i].LifeMs)
                {
                    if (!ripples[i].LastBounds.IsEmpty)
                        pendingClearRects.Add(ripples[i].LastBounds);
                    ripples.RemoveAt(i);
                }
            }
            for (int i = wakePoints.Count - 1; i >= 0; i--)
            {
                if (now - wakePoints[i].BornMs > wakePoints[i].LifeMs)
                {
                    if (!wakePoints[i].LastBounds.IsEmpty)
                        pendingClearRects.Add(wakePoints[i].LastBounds);
                    wakePoints.RemoveAt(i);
                }
            }
        }

        private Point ControlOriginInForm(Control ctrl)
        {
            if (ctrl == owner) return Point.Empty;
            Point screen = ctrl.PointToScreen(Point.Empty);
            return owner.PointToClient(screen);
        }

        private SolidBrush BrushForAlpha(int alpha)
        {
            int idx = Math.Max(0, Math.Min(inkAlphaBrushes.Length - 1, (alpha - 1) / 6));
            return inkAlphaBrushes[idx];
        }

        private SolidBrush GetPaperBrush(Color color)
        {
            if (cachedPaperBrush != null && cachedPaperColor == color) return cachedPaperBrush;
            if (cachedPaperBrush != null) cachedPaperBrush.Dispose();
            cachedPaperColor = color;
            cachedPaperBrush = new SolidBrush(color);
            return cachedPaperBrush;
        }

        private Pen GetContourPen(int alpha, float width)
        {
            if (cachedContourPen != null && cachedContourAlpha == alpha && Math.Abs(cachedContourWidth - width) < 0.05f)
                return cachedContourPen;
            if (cachedContourPen != null) cachedContourPen.Dispose();
            cachedContourAlpha = alpha;
            cachedContourWidth = width;
            cachedContourPen = new Pen(Color.FromArgb(alpha, Theme.Ink), width);
            return cachedContourPen;
        }

        private void RebuildDotSprites()
        {
            if (dotSprites != null && Math.Abs(spriteScale - scaleFactor) < 0.01f) return;
            DisposeDotSprites();
            spriteScale = scaleFactor;
            spriteSize = Math.Max(7, (int)Math.Ceiling(7f * scaleFactor));
            if ((spriteSize & 1) == 0) spriteSize++;
            dotSprites = new Bitmap[SpriteLevels];
            float center = spriteSize / 2f;

            for (int i = 0; i < SpriteLevels; i++)
            {
                float t = i / (float)(SpriteLevels - 1);
                float r = (0.55f + t * 1.55f) * scaleFactor;
                int alpha = (int)Math.Round(22f + t * 72f);
                var bmp = new Bitmap(spriteSize, spriteSize, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                using (var b = new SolidBrush(Color.FromArgb(alpha, Theme.Ink)))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.FillEllipse(b, center - r, center - r, r * 2f, r * 2f);
                }
                dotSprites[i] = bmp;
            }
        }

        private void DisposeDotSprites()
        {
            if (dotSprites == null) return;
            for (int i = 0; i < dotSprites.Length; i++)
            {
                if (dotSprites[i] != null) dotSprites[i].Dispose();
            }
            dotSprites = null;
        }

        private static bool IsOccluded(float x, float y, Rectangle[] occluded)
        {
            if (occluded == null || occluded.Length == 0) return false;
            int ix = (int)x;
            int iy = (int)y;
            for (int i = 0; i < occluded.Length; i++)
            {
                if (occluded[i].Contains(ix, iy)) return true;
            }
            return false;
        }

        internal void PaintBreathingField(Graphics g, Control target, Rectangle clipRect, Color basePaper,
            float spacingDip, int baseAlpha, float dotScale, bool drawContours, int contourAlpha)
        {
            PaintBreathingField(g, target, clipRect, basePaper, spacingDip, baseAlpha, dotScale, drawContours, contourAlpha, null);
        }

        // Ultra-lightweight monochrome breathing paper/halftone field using pre-rendered dot sprites,
        // reusable buffers, true Win32 clip visibility checks, and O(1) occlusion culling.
        internal void PaintBreathingField(Graphics g, Control target, Rectangle clipRect, Color basePaper,
            float spacingDip, int baseAlpha, float dotScale, bool drawContours, int contourAlpha, Rectangle[] occludedRects)
        {
            if (target == null || !target.IsHandleCreated || !owner.IsHandleCreated) return;
            g.FillRectangle(GetPaperBrush(basePaper), clipRect);

            if (clipRect.Width <= 1 || clipRect.Height <= 1) return;
            if (dotSprites == null) RebuildDotSprites();

            Point origin = ControlOriginInForm(target);
            long now = clock.ElapsedMilliseconds;
            float t = fieldPhase;
            float spacing = Math.Max(12f, spacingDip * scaleFactor);
            int halfSprite = spriteSize / 2;
            bool hasWaves = HasActiveWaves;

            GraphicsState saved = g.Save();
            try
            {
                if (occludedRects != null)
                {
                    for (int i = 0; i < occludedRects.Length; i++)
                        g.ExcludeClip(occludedRects[i]);
                }

                // 1. Subtle slow-drifting paper contour lines (reusable exact-length buffer + native ExcludeClip)
                if (drawContours && contourAlpha > 0)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Pen pen = GetContourPen(contourAlpha, Math.Max(1f, scaleFactor));
                    float stepY = Math.Max(34f, 44f * scaleFactor);
                    float stepX = Math.Max(32f, 40f * scaleFactor);
                    float y0 = (float)(Math.Floor((clipRect.Top - stepY) / stepY) * stepY);
                    int cols = (int)Math.Ceiling((clipRect.Width + stepX * 2) / stepX) + 1;
                    if (contourBuf.Length != Math.Max(2, cols)) contourBuf = new PointF[Math.Max(2, cols)];

                    for (float gy = y0; gy <= clipRect.Bottom + stepY; gy += stepY)
                    {
                        int count = 0;
                        for (float gx = clipRect.Left - stepX; count < contourBuf.Length; gx += stepX)
                        {
                            float wx = origin.X + gx;
                            float wy = origin.Y + gy;
                            float dy =
                                (float)Math.Sin(wx * 0.0085f + t * 0.62f + wy * 0.004f) * 6.8f * scaleFactor +
                                (float)Math.Cos(wx * 0.014f - t * 0.44f + wy * 0.007f) * 3.6f * scaleFactor;
                            contourBuf[count++] = new PointF(gx, gy + dy);
                        }
                        if (count >= 2) g.DrawLines(pen, contourBuf);
                    }
                }

                // 2. Fast pre-rendered halftone dot-sprite stamping strictly outside occluded panels/mats
                g.SmoothingMode = SmoothingMode.None;
                g.CompositingQuality = CompositingQuality.HighSpeed;

                float startY = (float)(Math.Floor((origin.Y + clipRect.Top - spacing) / spacing) * spacing) - origin.Y;
                float endY = clipRect.Bottom + spacing;
                float startXBase = (float)(Math.Floor((origin.X + clipRect.Left - spacing) / spacing) * spacing) - origin.X;
                float endX = clipRect.Right + spacing;

                float levelGain = (baseAlpha / 52f) * dotScale;

                for (float y = startY; y <= endY; y += spacing)
                {
                    float wy = origin.Y + y;
                    int rowIdx = (int)Math.Round(wy / spacing);
                    float rowShift = (rowIdx & 1) != 0 ? spacing * 0.5f : 0f;

                    for (float x = startXBase - rowShift; x <= endX; x += spacing)
                    {
                        if (IsOccluded(x, y, occludedRects)) continue;

                        float wx = origin.X + x;
                        float waveA = (float)Math.Sin(wx * 0.011f + wy * 0.009f - t * 0.72f);
                        float waveB = (float)Math.Cos(wx * 0.007f - wy * 0.013f + t * 0.48f);
                        float breath = 0.5f + 0.5f * (waveA * 0.62f + waveB * 0.38f);

                        float dx = 0f;
                        float dy = 0f;
                        float boost = 0f;

                        if (hasWaves)
                        {
                            for (int i = 0; i < ripples.Count; i++)
                            {
                                InkRipple rp = ripples[i];
                                if (rp.StaticPulse) continue;
                                long age = now - rp.BornMs;
                                if (age < 0 || age > rp.LifeMs) continue;
                                float p = age / (float)rp.LifeMs;
                                float eased = 1f - (float)Math.Pow(1f - p, 2.65);
                                float curR = 5f * scaleFactor + rp.MaxRadius * eased;
                                float vx = wx - rp.X;
                                float vy = wy - rp.Y;
                                float band = 26f * scaleFactor;
                                float maxDist = curR + band;
                                float distSq = vx * vx + vy * vy;
                                if (distSq > maxDist * maxDist || distSq < 1f) continue;
                                float dist = (float)Math.Sqrt(distSq);
                                float diff = Math.Abs(dist - curR);
                                if (diff < band)
                                {
                                    float fadeIn = Math.Min(1f, age / 36f);
                                    float env = (float)Math.Cos((diff / band) * Math.PI * 0.5) * (1f - p) * fadeIn;
                                    float push = env * 6.4f * scaleFactor * rp.Strength;
                                    dx += (vx / dist) * push;
                                    dy += (vy / dist) * push;
                                    boost += env * 1.15f;
                                }
                            }

                            for (int j = 0; j < wakePoints.Count; j++)
                            {
                                WakePoint wp = wakePoints[j];
                                long age = now - wp.BornMs;
                                if (age < 0 || age > wp.LifeMs) continue;
                                float fade = 1f - age / (float)wp.LifeMs;
                                float vx = wx - wp.X;
                                float vy = wy - wp.Y;
                                float wakeR = 28f * scaleFactor;
                                float distSq = vx * vx + vy * vy;
                                if (distSq < wakeR * wakeR && distSq > 1f)
                                {
                                    float dist = (float)Math.Sqrt(distSq);
                                    float env = (1f - dist / wakeR) * fade;
                                    dx += (vx / dist) * env * 3.6f * scaleFactor;
                                    dy += (vy / dist) * env * 3.6f * scaleFactor;
                                    boost += env * 0.65f;
                                }
                            }
                        }

                        float normLevel = (breath * 0.72f + boost * 0.55f) * levelGain;
                        int spriteIdx = Math.Max(0, Math.Min(SpriteLevels - 1, (int)Math.Round(normLevel * (SpriteLevels - 1))));
                        g.DrawImageUnscaled(dotSprites[spriteIdx], (int)Math.Round(x + dx) - halfSprite, (int)Math.Round(y + dy) - halfSprite);
                    }
                }
            }
            finally
            {
                g.Restore(saved);
            }
        }

        // Paint continuous multi-harmonic liquid ink wavefronts + local halftone refraction + smooth curved wake
        // strictly in screen-only paint pass (never touches exported bitmaps).
        internal void PaintLiquidOverlay(Graphics g, Control target)
        {
            if (disposed || !HasActiveWaves || target == null || !target.IsHandleCreated || !owner.IsHandleCreated)
                return;

            long now = clock.ElapsedMilliseconds;
            Point origin = ControlOriginInForm(target);
            RectangleF localClip = g.ClipBounds;
            Rectangle formClip = Rectangle.Round(new RectangleF(
                localClip.X + origin.X - 2f,
                localClip.Y + origin.Y - 2f,
                localClip.Width + 4f,
                localClip.Height + 4f));

            GraphicsState saved = g.Save();
            try
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TranslateTransform(-origin.X, -origin.Y);

                // 1. Hold-and-drag smooth curved liquid wake ribbon + micro droplets
                if (wakePoints.Count >= 2)
                {
                    for (int i = 0; i < wakePoints.Count; i++)
                    {
                        WakePoint point = wakePoints[i];
                        long age = now - point.BornMs;
                        if (age < 0 || age > point.LifeMs) continue;
                        PointF startPt, endPt;
                        Rectangle segBox = WakeSpan(i, out startPt, out endPt);
                        var ctrlPt = new PointF(point.X, point.Y);
                        if ((startPt == ctrlPt && endPt == ctrlPt) || !segBox.IntersectsWith(formClip)) continue;

                        float ratio = 1f - age / (float)point.LifeMs;
                        float smoothRatio = ratio * ratio * (3f - 2f * ratio);
                        int lineAlpha = Math.Max(4, (int)Math.Round(smoothRatio * 68f));
                        float lineW = Math.Max(0.85f, smoothRatio * 3.0f * scaleFactor);

                        // Convert quadratic (startPt, ctrlPt, endPt) to exact cubic Bezier
                        PointF c1 = new PointF(startPt.X + (ctrlPt.X - startPt.X) * 0.6667f, startPt.Y + (ctrlPt.Y - startPt.Y) * 0.6667f);
                        PointF c2 = new PointF(endPt.X + (ctrlPt.X - endPt.X) * 0.6667f, endPt.Y + (ctrlPt.Y - endPt.Y) * 0.6667f);

                        using (var pen = new Pen(Color.FromArgb(lineAlpha, Theme.Ink), lineW)
                        {
                            StartCap = LineCap.Round,
                            EndCap = LineCap.Round
                        })
                        {
                            g.DrawBezier(pen, startPt, c1, c2, endPt);
                        }

                        if ((i & 1) == 0 && smoothRatio > 0.22f)
                        {
                            float ang = (float)Math.Atan2(endPt.Y - startPt.Y, endPt.X - startPt.X) + (float)(Math.PI * 0.5);
                            float spread = ((1f - smoothRatio) * 9.5f + 2.8f) * scaleFactor;
                            float dr = (1.05f * smoothRatio + 0.42f) * scaleFactor;
                            SolidBrush dotBrush = BrushForAlpha((int)Math.Round(smoothRatio * 66f));
                            float sx = (float)Math.Cos(ang) * spread;
                            float sy = (float)Math.Sin(ang) * spread;
                            g.FillEllipse(dotBrush, point.X + sx - dr, point.Y + sy - dr, dr * 2f, dr * 2f);
                            g.FillEllipse(dotBrush, point.X - sx - dr, point.Y - sy - dr, dr * 2f, dr * 2f);
                        }
                    }
                }

                // 2. Click liquid ink wavefronts (tight per-ripple clip test + zero-alloc precomputed circle trig)
                for (int i = 0; i < ripples.Count; i++)
                {
                    InkRipple rp = ripples[i];
                    long age = now - rp.BornMs;
                    if (age < 0 || age > rp.LifeMs) continue;

                    Rectangle rpBox = ComputeRippleBounds(rp, now);
                    if (!rpBox.IntersectsWith(formClip)) continue;

                    float p = age / (float)rp.LifeMs;

                    if (rp.StaticPulse)
                    {
                        int alpha = Math.Max(4, (int)Math.Round((1f - p) * 86f));
                        float r = (11f + p * 6f) * scaleFactor;
                        using (var pen = new Pen(Color.FromArgb(alpha, Theme.Ink), Math.Max(1.2f, 1.5f * scaleFactor)))
                            g.DrawEllipse(pen, rp.X - r, rp.Y - r, r * 2f, r * 2f);
                        continue;
                    }

                    float fadeIn = Math.Min(1f, age / 36f);
                    float easeR = 1f - (float)Math.Pow(1f - p, 2.65);
                    float r1 = 5f * scaleFactor + rp.MaxRadius * easeR;
                    int alphaMain = Math.Max(3, (int)Math.Round(Math.Pow(1f - p, 1.5) * fadeIn * 116f));
                    float wMain = Math.Max(0.7f, ((1f - p) * 2.35f + 0.42f) * scaleFactor);

                    for (int k = 0; k < WaveRingSteps; k++)
                    {
                        float th = WaveTheta[k];
                        float wobble = 1f
                            + 0.056f * (float)Math.Sin(3f * th + rp.Seed + p * 4.2f)
                            + 0.030f * (float)Math.Cos(5f * th - rp.Seed * 1.3f - p * 5.6f)
                            + 0.016f * (float)Math.Sin(7f * th + rp.Seed * 0.7f + p * 3.0f);
                        float rr = r1 * wobble;
                        waveRingPts[k] = new PointF(rp.X + WaveCos[k] * rr, rp.Y + WaveSin[k] * rr);
                    }
                    using (var pen = new Pen(Color.FromArgb(alphaMain, Theme.Ink), wMain))
                        g.DrawClosedCurve(pen, waveRingPts, 0.25f, FillMode.Alternate);

                    // Secondary trailing capillary wavefront
                    if (p > 0.07f)
                    {
                        float p2 = Math.Min(1f, (p - 0.07f) / 0.93f);
                        float r2 = 4f * scaleFactor + rp.MaxRadius * 0.72f * (1f - (float)Math.Pow(1f - p2, 2.35));
                        int alpha2 = Math.Max(3, (int)Math.Round(Math.Pow(1f - p2, 1.6) * 66f));
                        float w2 = Math.Max(0.55f, (1f - p2) * 1.3f * scaleFactor);
                        for (int k = 0; k < WaveRingSteps; k++)
                        {
                            float th = WaveTheta[k];
                            float wobble2 = 1f
                                + 0.046f * (float)Math.Cos(4f * th - rp.Seed + p2 * 3.6f)
                                + 0.022f * (float)Math.Sin(6f * th + rp.Seed * 0.9f);
                            float rr = r2 * wobble2;
                            waveRingPts[k] = new PointF(rp.X + WaveCos[k] * rr, rp.Y + WaveSin[k] * rr);
                        }
                        using (var pen2 = new Pen(Color.FromArgb(alpha2, Theme.Ink), w2))
                            g.DrawClosedCurve(pen2, waveRingPts, 0.25f, FillMode.Alternate);
                    }

                    // Local monochrome halftone micro-refraction ring riding inside the passing crest
                    const int dotCount = 16;
                    int dotAlpha = Math.Max(4, (int)Math.Round(Math.Pow(1f - p, 1.4) * fadeIn * 92f));
                    SolidBrush db = BrushForAlpha(dotAlpha);
                    for (int d = 0; d < dotCount; d++)
                    {
                        float th = (float)(d * Math.PI * 2.0 / dotCount) + rp.Seed * 0.5f + p * 0.35f;
                        float jitter = (float)Math.Sin(d * 3.7f + rp.Seed) * 5.2f * scaleFactor;
                        float rr = Math.Max(4f, r1 * 0.86f + jitter);
                        float dr = Math.Max(0.55f, (1f - p) * 1.55f * scaleFactor * (0.65f + 0.35f * (float)Math.Cos(d * 2.1f)));
                        float px = rp.X + (float)Math.Cos(th) * rr;
                        float py = rp.Y + (float)Math.Sin(th) * rr;
                        g.FillEllipse(db, px - dr, py - dr, dr * 2f, dr * 2f);
                    }
                }
            }
            finally
            {
                g.Restore(saved);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            timer.Stop();
            timer.Dispose();
            if (filterAttached)
            {
                Application.RemoveMessageFilter(this);
                filterAttached = false;
            }
            owner.HandleCreated -= OnOwnerStateChanged;
            owner.VisibleChanged -= OnOwnerStateChanged;
            owner.Resize -= OnOwnerStateChanged;
            owner.Deactivate -= OnOwnerDeactivate;
            DisposeDotSprites();
            if (cachedPaperBrush != null) { cachedPaperBrush.Dispose(); cachedPaperBrush = null; }
            if (cachedContourPen != null) { cachedContourPen.Dispose(); cachedContourPen = null; }
            for (int i = 0; i < inkAlphaBrushes.Length; i++)
            {
                if (inkAlphaBrushes[i] != null)
                {
                    inkAlphaBrushes[i].Dispose();
                    inkAlphaBrushes[i] = null;
                }
            }
        }
    }
}
