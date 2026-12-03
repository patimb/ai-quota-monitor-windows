# AI Quota Monitor: macOS UI reference (for the Windows/WPF port)

> **Audience:** Claude working on the Windows version.
> **Rule:** the macOS build (v1.0.0, December 2026) is the **graphical and behavioral reference**. Reproduce it pixel for pixel and timing for timing. When this file and the old Windows code disagree, this file wins.
> **Source of truth:** `~/Developer/AI-Quota-Monitor/AIQuotaMonitor/`. Files: `FloatingBarPanel.swift` (dashboard), `TouchBarViews.swift` (progress bars, icon badges, animations), `AgentModel.swift` (state and timings), `QuotaProvider.swift` (`ActivityMonitor`), `AgentIcons.swift` (logos, links, About).

**Units.** All sizes are in macOS points. On Windows, 1 pt = 1 WPF DIP. Colors are sRGB.

---

## 0. Captures

| State | File |
|---|---|
| Dashboard at rest (all agents idle) | `docs/captures/dashboard-idle.jpg` |
| Dashboard active (Claude working: glow, halo, accent border, accent %) | `docs/captures/dashboard-active.jpg` |
| Touch Bar (no Windows equivalent; reference only) | `docs/captures/touchbar.png` |
| About window | `docs/captures/about.jpg` |

---

## 1. Floating dashboard: layout

The dashboard is a borderless floating window: a single horizontal strip that you can drag and pin.

```
┌─(4pt transparent margin)──────────────────────────────────────────────────────────────────────┐
│ ╭─ bar: radius 13, padding H8 V7 ─────────────────────────────────────────────────────────╮ │
│ │ ⠿  [Claude 224×70] [Codex 224×70] [Antigravity 224×70] [Grok 224×70] [⇕ 22] [TB 44] [2×3 btns] │ │
│ ╰───────────────────────────────────────────────────────────────────────────────────────────╯ │
└───────────────────────────────────────────────────────────────────────────────────────────────┘
```

### Strip and bar

- **Horizontal spacing:** 8 between every element of the strip.
- **Bar background:** `#08090C`, opacity 0.97.
- **Bar border:** white at 13% opacity, 0.9 thick, corner radius 13 (continuous / squircle).
- **Outer transparent margin:** 4 on every side.

### Drag grip

- 3 rows × 2 dots. Each dot is 2.5 in diameter, white at 24% opacity, with 2.5 spacing.
- Padding: leading 4, trailing 1.

### Cards

- **Order:** Claude Code, Codex, Antigravity, Grok.
- **Size:** fixed width 224. Height 70 in **Detailed** mode, 50 in **Compact** mode.

### Mode toggle

- Size: 22 × card height, corner radius 7.
- Symbol: `rectangle.expand.vertical` in Compact mode, `rectangle.compress.vertical` in Detailed mode.
- Symbol size 9.5 semibold.
- When Detailed:
  - symbol color `#73EBFF` (0.45, 0.92, 1.0);
  - fill white 10%;
  - border `#73EBFF` at 32%, 0.75 thick.
- Otherwise:
  - symbol white 55%;
  - fill white 5%;
  - border white 9%.

### TB pill (Touch Bar)

- Size: 44 × card height, corner radius 8.5.
- Content: a 5-pt status dot, then "TB" in 8.5 bold, then the status in 7.5 bold.
- ON: green `#3DE08F`, background `#14422E` at 75%.
- FOCUS: amber `#FAC747`, background `#473308` at 65%.
- OFF: background `#16171D`.
- On Windows, keep the pill for parity. It can show "—" or be omitted if there is no Touch Bar equivalent, but keep the width so the layout stays the same.

### Utility button grid

- Two rows: Refresh · Capture · Clash on top, Pin · Hide below.
- Every button is 22 wide × `(cardHeight − 4) / 2` tall: **33** in Detailed mode, **23** in Compact mode.
- Row and column spacing 4. Corner radius 5. Fill white 6%. Trailing padding 2.

| Button | Symbol | Color |
|---|---|---|
| Refresh | `arrow.clockwise` | white 58%; `#59C7FF` while refreshing (disabled during the refresh) |
| Capture | `camera`, then `checkmark` for **1.25 s** after a copy | white 58%; green `#3DE08F` + fill `#14472E` at 75% for the checkmark |
| Clash Your Quotas | SF Symbol `figure.boxing`, 11 pt | **yellow `#FACC15`** (validated, do not change). Opens https://quotas.zorveo.xyz |
| Pin | `pin.fill` / `pin.slash` | ON: `#73EBFF`, fill 12%. OFF: white 45%, fill 5% |
| Hide | `minus`, bold | white 55% |

All button symbols are 9.5 semibold. Every button has a tooltip; see the `.help(...)` strings in `FloatingBarPanel.swift`.

---

## 2. Agent card

```
┌ card 224×70, radius 9, border 0.85 ────────────────────────────────┐
│ 3 ┌34×34┐ 5 │ Claude Code [LIVE]                  ● 76%          │
│   │badge│   │ Opus 5.5                                            │
│   │ 26ø │   │ ███████████████░░░░░░░  3:37:21                     │  ← 5h bar, height 5.5
│   └─────┘   │ Weekly 16:27:21                         87%          │
│             │ ████████████████████████░░                           │  ← weekly bar, height 4.5
└──────────────────────────────────────────────────────────── 8 ──┘
```

### Spacing

- Leading padding 3. Icon frame 34 × 34, vertically centered. Gap 5 between icon and text. Trailing padding 8.
- Text column: vertical stack aligned left, spacing 2.5.
- Row 3 (the 5-hour bar) has 1.5 of extra top padding. The weekly block has 2 of extra top padding.

### Typography

Font: SF Pro, the system font. On Windows use **Segoe UI Variable** (fallback: Segoe UI). Every number uses **tabular digits**: in WPF, `Typography.NumeralAlignment="Tabular"`.

| Element | Size / weight | Color |
|---|---|---|
| Provider name | 10.5 semibold | white 92% |
| Mode badge text | 7.0 bold | see §2.3 |
| Session percentage | 11 bold, tabular | see §2.2 |
| Model / effort line | 8.5 regular, single line, ellipsis at the end | white 48% |
| Compact only: "W 87%" after the bar | 8.5 semibold, tabular | white 62% |
| 5h countdown | 9.0 medium, tabular | white 48% |
| "Weekly" label | 8.0 medium | white 55% |
| Weekly countdown | 8.0 medium, tabular | white 42% |
| Weekly percentage | 8.5 bold, tabular | white 84% (low: `#FF4D42`; ERR/OFF: same as session %) |

### Text formats

- **Session percentage:** `"\(Int(round(pct)))%"`. Show `--` when the provider is OFF or ERR.
- **Countdown under 1 day:** `H:MM:SS` (for example `3:37:21`).
- **Countdown of 1 day or more:** `Nd Hh`.
- **Weekly countdown:** `Nd HH:MM:SS` (for example `6d 23:58:07`).
- **Countdowns tick every second.** Floor the seconds; never round them.
- **Model line:** the detected model, plus the effort in parentheses when known (for example `GPT-6.2 Sol (Low)`).
  - Suffix ` (cfg)` when the model comes from the configuration file rather than an active session.
  - Fall back to the default subtitle: `Claude subscription`, `Codex quota`, `Gemini Models`, `Grok 4.2`.

### 2.1 Card background and border, by state

Priority: flash > ERR > OFF > low > working > idle.

| State | Fill | Border (0.85) |
|---|---|---|
| Reset flash (after a long press) | unchanged | white 80% for **0.38 s** |
| ERR | `#1C1112` | `#FF5752` at 45% |
| OFF | `#111216` | white 9% |
| Low quota (< 10%) | `#211113` | `#FF403B` at 65% |
| **Working** (not OFF/ERR) | `#181A22` + accent overlay at **7%** | **agent accent at 85%, 2.0 thick** + outer halo (§2.6) |
| Idle | `#13151B` | white 11% |

Transitions:
- fill and border when the agent **becomes** active: ease-out **0.25 s**. When it becomes idle: **immediate**, with no animation;
- mode change: ease-out 0.25 s;
- flash: ease-out 0.35 s.

### 2.2 Session percentage color

| State | Color |
|---|---|
| ERR | `#FF6B66` at 75% |
| OFF | white 42% |
| Low (< 10%) | `#FF4D42` |
| Working | the agent's **bright accent** |
| Otherwise | white |

### 2.3 Mode badge (LIVE / SIM / OFF / ERR)

Text 7 bold. Padding H4 V1. Corner radius 3.5. Border 0.6 thick: LIVE text at 42%, SIM 45%, ERR 48%, OFF white 22%.

| Mode | Text | Background |
|---|---|---|
| LIVE | `#3DE08F` | `#145233` at 62% |
| SIM | `#59BDFF` | `#123866` at 65% |
| OFF | `#A3A3A3` | white 10% (border white 22%) |
| ERR | `#FF5C57` | `#61141A` at 65% |

### 2.4 Agent colors

| Agent | accent | accentBright | Logo |
|---|---|---|---|
| Claude Code | `#FF7A2E` | `#FFA857` | starburst, filled with accent |
| Codex | `#F0F0F0` | `#F0F0F0` | OpenAI blossom, `#F0F0F0` |
| Antigravity | `#0FE0FF` | `#73F5FF` | multicolor "A" logo, its own colors |
| Grok | `#B794F6` | `#D1BDFF` | official Grok mark, even-odd fill, accent |

### 2.5 Logos: size, position, centering

- **Floating card:** the icon view is 34 × 34. A circular **badge of diameter 26** sits exactly in its center.
  - Badge fill `#1A1C26`.
  - Badge border: accent at 35%, 0.85 thick.
  - The **logo glyph measures 26 × 0.72 = 18.7**, centered on both axes.
  - The glyph fits proportionally inside a square, with no padding and no offset.
- **Touch Bar:** badge diameter 21, glyph 15.1 (same 0.72 ratio).
- The logos are vector paths in `AgentIcons.swift`, drawn in a 24 × 24 viewBox and then scaled. Grok uses `drawGrokMark`, and its path can be pasted directly into WPF `Path.Data`. Export the other logos as XAML `Geometry` from the same drawing code; never use bitmaps.

### 2.6 Active card halo

- Drawn behind the card, in the agent accent. It never changes the size or position of the card; the four slots stay fixed.
- Pulse: `phase = 0.5 − 0.5·cos(2πt / 2.4 s)`, so a smooth 2.4 s cycle with no blinking.
  - Shadow opacity: 0.30 + 0.25·phase.
  - Blur radius: 4 + 3·phase pt. In WPF, `BlurRadius` ≈ 2 × this value.
- It exists only while the card is active and is removed instantly when the card becomes idle.
- Each card is independent, so several agents can be highlighted at the same time.
- Capture: `docs/captures/dashboard-codex-active.jpg` (Codex and Claude both active).

---

## 3. Progress bars (`QuotaProgressBarView`)

- **Height:** 5.5 for the 5-hour bar, 4.5 for the weekly bar.
- **Shape:** capsule (radius = height / 2).
- **Track:** white 12%, or white 8% when the provider is OFF or ERR.
- **Fill:** a horizontal gradient, left to right.

| State | Gradient |
|---|---|
| Normal | accent at 85% → accentBright |
| Low (< 10%) | `#E0242E` → `#FF4D47` |
| OFF / ERR | gray 45% → gray 55%, both at 60% opacity; fraction 0 |

The fill is a **mask** on a full-width gradient: the gradient does not stretch, it is revealed. Its width is `max(height, width × fraction)` when fraction > 0, otherwise 0.

Animations:
- fraction change: linear, **0.08 s**;
- color change: 0.25 s.

### 3.1 Shimmer: while the agent is working

- A white band moves across the fill.
- Band gradient: white 0% → white 55% → white 0%, with stops at 0, 0.5 and 1.
- Band width: `max(24, barWidth × 0.42)`.
- The band starts at `x = −bandWidth` and moves by translation from 0 to `barWidth + bandWidth × 1.4`.
- Timing: **1.15 s**, ease-in-out, repeats forever.
- It is clipped to the fill, so you only see it on the filled part.
- On stop, the band fades out over 0.2 s and the animation is removed.
- The weekly bar shimmers only for agents without a live quota (Grok).

### 3.2 Reset flash: after a long press

- Fill animation: the mask width moves to the new fraction over **0.28 s**, ease-out.
- Flash: a white overlay on the fill goes from opacity 0.78 to 0 over **0.44 s**, ease-out.

---

## 4. Icon badge animations (`AgentIconButtonView`)

### 4.1 Working glow

Starts when `isWorking` becomes true and stops when it becomes false.

1. **Badge restyle**, 0.22 s:
   - fill: accent at 20%;
   - border: accentBright at 90%, 1.15 thick.
2. **Glow:**
   - the badge drop shadow uses the accent color with offset 0;
   - `shadowRadius` goes 3 → 8.5 and `shadowOpacity` goes 0.42 → 0.98;
   - **1.05 s** ease-in-out, autoreverse, repeats forever.
3. **Halo:**
   - a circle stroke the size of the badge, accent at 75%, 1.4 thick;
   - scale 0.98 → 1.32 and opacity 0.78 → 0;
   - **1.35 s** ease-out, repeats forever (no autoreverse).

**Stop:** remove the three animations. Over 0.25 s, restore the idle badge: fill `#1A1C26`, border accent at 35% / 0.85, shadow 0, halo opacity 0.

### 4.2 Tap bounce: short click on the icon

- Badge scale keyframes 1 → 0.86 → 1.05 → 1.
- Key times 0, 0.35, 0.75, 1.
- **0.22 s**, ease-out.

### 4.3 Reset feedback: long press of 1 s

1. **Badge pop:** scale 1 → 1.18 → 0.96 → 1 at key times 0, 0.35, 0.72, 1; **0.34 s**, ease-out.
2. **White ring:** a circle stroke the size of the badge, white at 90%, 1.6 thick. Scale 0.92 → 1.46 and opacity 0.95 → 0 over **0.45 s**, ease-out.
3. **Arc sweep:**
   - Color: accentBright mixed 45% with white. Thickness 1.8, round caps.
   - Path: starts at the top (90°) and goes clockwise for a full turn.
   - strokeEnd goes 0 → 1 in **0.28 s**, ease-out, and holds.
   - Opacity keyframes 1 → 1 → 0 at key times 0, 0.55, 1, over **0.56 s**.

### 4.4 Low-quota dot

Shown before the percentage when the session quota is under 10%.

- **Frame:** 9 × 9 (8 × 8 on the Touch Bar). The dot is 68% of the frame.
- **Color:** red `#FF3B30`, with a glow (shadow radius 3, opacity 0.9).
- **Pulse ring:** scale 1 → 2.3 and opacity 0.85 → 0, **0.95 s** ease-out, repeats forever.
- **Core:** opacity 1 → 0.45, **0.55 s** ease-in-out, autoreverse, repeats forever.

### 4.5 Reduce Motion

When the system asks for reduced motion (on Windows: `SystemParameters.ClientAreaAnimation == false`, or *Settings › Accessibility › Animation effects* off), the click pulse is **not** started. Real activity still updates the colors.

---

## 5. Activity detection: real, passive, no inference

`isWorking = activityActive || now < pulseUntil`

### 5.1 `activityActive`: watch the agents' session files

No CLI calls and no API calls. Only file-system events.

| Agent | Folders watched, recursively (macOS → Windows) |
|---|---|
| Claude Code | `~/.claude/projects` → `%USERPROFILE%\.claude\projects` |
| Codex | `~/.codex/sessions` → `%USERPROFILE%\.codex\sessions` |
| Antigravity | `~/.gemini/antigravity/{conversations,brain}` and `~/.gemini/antigravity-cli/{conversations,brain}` → same under `%USERPROFILE%` |
| Grok | none (simulated) |

- Any write, creation or rename in these folders sets `lastWrite[agent] = now`.
- The agent is **active while `now − lastWrite < 25 s`**.
- **Excluded:** Claude events whose relative path starts with the **probe folder's** project name. That name is the absolute probe path with every non-alphanumeric ASCII character replaced by `-`, compared in lowercase. The app's own `/usage` reads must never light up the card.
- **Hot detection:** every **10 s**, the app watches any of these folders that has appeared since launch, so agents installed after launch are picked up. The rescan is idempotent.
- **Latency:** the macOS FSEvents latency is 0.5 s.

Windows equivalent: one `FileSystemWatcher` per folder, with `IncludeSubdirectories = true` and `NotifyFilter = LastWrite | FileName | Size`. Keep the buffer large (64 KB) and catch `Error` by recreating the watcher.

### 5.2 `pulseUntil`: short click

- A short click sets `pulseUntil = now + 1.44 s` (240 ms × 2 × 3). The card shows the full working state (glow, halo, shimmer, accent border, accent %) for 1.44 s.
- **Claude:** the pulse only, with no simulation.
- **Codex, Antigravity, Grok:** the pulse, plus a **20-second simulation**:
  - SIM badge;
  - session = current − 7, floored at 0; weekly = current − 2, floored at 0;
  - each click restarts the 20 s.
- **Long press (1 s):**
  - cancels the simulation;
  - restores the real values;
  - clears the pulse;
  - increments `resetGeneration`, which triggers §4.3, §3.2 and the card's white border flash (§2.1).
- A click and a long press are exclusive: the click waits for the long press to fail. Movement tolerance is 14 pt.

### 5.3 Timers

| Timer | Period | Role |
|---|---|---|
| UI tick | **0.25 s** | Countdowns, activity expiry, simulation and pulse expiry. Publish only if the snapshot changed. |
| Folder rescan | 10 s | Hot detection (§5.1) |
| Model poll | 15 s | Local config and session files only |
| Live quota refresh | 5 min + at launch + Refresh button | The official local CLIs only. Never send inference requests. |

### 5.4 Stop conditions

| Animation | Stops when… |
|---|---|
| Glow, halo, shimmer | `isWorking` becomes false: 25 s after the last file write, **and** the pulse has expired |
| Pulse | 1.44 s after the click, or immediately on a long press |
| Simulation | 20 s after the last click, or immediately on a long press |
| Low-quota dot | the quota is back ≥ 10%, or the provider is OFF or ERR |
| Capture checkmark | 1.25 s |
| Reset effects | one-shot (≤ 0.56 s) |

---

## 6. WPF snippets

### 6.1 Palette (`Colors.xaml`)

```xml
<Color x:Key="BarBg">#F708090C</Color>            <!-- #08090C @ 0.97 -->
<Color x:Key="CardIdle">#FF13151B</Color>
<Color x:Key="CardWorking">#FF181A22</Color>
<Color x:Key="CardLow">#FF211113</Color>
<Color x:Key="CardOff">#FF111216</Color>
<Color x:Key="CardErr">#FF1C1112</Color>
<Color x:Key="BadgeFill">#FF1A1C26</Color>
<Color x:Key="ClaudeAccent">#FFFF7A2E</Color> <Color x:Key="ClaudeBright">#FFFFA857</Color>
<Color x:Key="CodexAccent">#FFF0F0F0</Color>  <Color x:Key="CodexBright">#FFF0F0F0</Color>
<Color x:Key="AgyAccent">#FF0FE0FF</Color>    <Color x:Key="AgyBright">#FF73F5FF</Color>
<Color x:Key="GrokAccent">#FFB794F6</Color>   <Color x:Key="GrokBright">#FFD1BDFF</Color>
<Color x:Key="ClashYellow">#FFFACC15</Color>
<Color x:Key="LowA">#FFE0242E</Color> <Color x:Key="LowB">#FFFF4D47</Color>
```

### 6.2 Progress bar with masked gradient and shimmer

```xml
<Grid x:Name="Bar" Height="5.5" ClipToBounds="True">
  <Border CornerRadius="2.75" Background="#1FFFFFFF"/>                       <!-- track: white 12% -->
  <Border x:Name="Fill" CornerRadius="2.75" HorizontalAlignment="Left" Width="0" ClipToBounds="True">
    <Grid Width="{Binding ActualWidth, ElementName=Bar}" HorizontalAlignment="Left">
      <Grid.Background>
        <LinearGradientBrush StartPoint="0,0.5" EndPoint="1,0.5">
          <GradientStop Offset="0" Color="#D9FF7A2E"/>                        <!-- accent @85% -->
          <GradientStop Offset="1" Color="#FFFFA857"/>                        <!-- accentBright -->
        </LinearGradientBrush>
      </Grid.Background>
      <Rectangle x:Name="Shimmer" HorizontalAlignment="Left" Opacity="0">
        <Rectangle.Fill>
          <LinearGradientBrush StartPoint="0,0.5" EndPoint="1,0.5">
            <GradientStop Offset="0" Color="#00FFFFFF"/>
            <GradientStop Offset="0.5" Color="#8CFFFFFF"/>                    <!-- 55% -->
            <GradientStop Offset="1" Color="#00FFFFFF"/>
          </LinearGradientBrush>
        </Rectangle.Fill>
        <Rectangle.RenderTransform><TranslateTransform x:Name="ShimmerX"/></Rectangle.RenderTransform>
      </Rectangle>
    </Grid>
  </Border>
</Grid>
```

```csharp
// Fill width: linear 80 ms
void SetFraction(double f) {
    double w = Bar.ActualWidth, h = Bar.ActualHeight;
    double target = f > 0 ? Math.Max(h, w * f) : 0;
    Fill.BeginAnimation(WidthProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(80)));
}

// Shimmer: 1.15 s ease-in-out, forever
void StartShimmer() {
    double w = Bar.ActualWidth, band = Math.Max(24, w * 0.42);
    Shimmer.Width = band; Shimmer.Margin = new Thickness(-band, 0, 0, 0); Shimmer.Opacity = 1;
    ShimmerX.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, w + band * 1.4,
        TimeSpan.FromSeconds(1.15)) { RepeatBehavior = RepeatBehavior.Forever,
        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
}

void StopShimmer() {
    Shimmer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)));
    ShimmerX.BeginAnimation(TranslateTransform.XProperty, null);
}
```

### 6.3 Icon badge: glow + halo (working)

```xml
<Grid Width="34" Height="34">
  <Ellipse x:Name="Halo" Width="26" Height="26" Stroke="#BFFF7A2E" StrokeThickness="1.4" Opacity="0"
           RenderTransformOrigin="0.5,0.5"><Ellipse.RenderTransform><ScaleTransform x:Name="HaloS"/></Ellipse.RenderTransform></Ellipse>
  <Ellipse x:Name="Badge" Width="26" Height="26" Fill="#FF1A1C26" Stroke="#59FF7A2E" StrokeThickness="0.85"
           RenderTransformOrigin="0.5,0.5">
    <Ellipse.Effect><DropShadowEffect x:Name="Glow" Color="#FF7A2E" ShadowDepth="0" BlurRadius="0" Opacity="0"/></Ellipse.Effect>
    <Ellipse.RenderTransform><ScaleTransform x:Name="BadgeS"/></Ellipse.RenderTransform>
  </Ellipse>
  <Path x:Name="Logo" Width="18.7" Height="18.7" Stretch="Uniform" Fill="#FFFF7A2E" Data="{StaticResource ClaudeGeometry}"/>
</Grid>
```

```csharp
void StartWorkingGlow() {
    var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
    // Core Animation shadowRadius ≈ WPF BlurRadius / 2
    Glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(6, 17, TimeSpan.FromSeconds(1.05))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
    Glow.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0.42, 0.98, TimeSpan.FromSeconds(1.05))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });

    var halo = TimeSpan.FromSeconds(1.35); var outEase = new QuadraticEase { EasingMode = EasingMode.EaseOut };
    foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        HaloS.BeginAnimation(p, new DoubleAnimation(0.98, 1.32, halo) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = outEase });
    Halo.BeginAnimation(OpacityProperty, new DoubleAnimation(0.78, 0, halo) { RepeatBehavior = RepeatBehavior.Forever, EasingFunction = outEase });

    AnimateBrush(Badge.Fill, Color.FromArgb(0x33, 0xFF, 0x7A, 0x2E), 220);   // accent @20%
    AnimateBrush(Badge.Stroke, Color.FromArgb(0xE6, 0xFF, 0xA8, 0x57), 220); // bright @90%
    Badge.StrokeThickness = 1.15;
}

void StopWorkingGlow() {
    Glow.BeginAnimation(DropShadowEffect.BlurRadiusProperty, null); Glow.BlurRadius = 0;
    Glow.BeginAnimation(DropShadowEffect.OpacityProperty, null); Glow.Opacity = 0;
    HaloS.BeginAnimation(ScaleTransform.ScaleXProperty, null); HaloS.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    Halo.BeginAnimation(OpacityProperty, null); Halo.Opacity = 0;
    AnimateBrush(Badge.Fill, Color.FromRgb(0x1A, 0x1C, 0x26), 250);
    AnimateBrush(Badge.Stroke, Color.FromArgb(0x59, 0xFF, 0x7A, 0x2E), 250); Badge.StrokeThickness = 0.85;
}

// Tap bounce 0.22 s · reset pop 0.34 s
void Keyframes(ScaleTransform s, double[] v, double[] t, double secs) {
    foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) {
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(secs) };
        for (int i = 0; i < v.Length; i++)
            a.KeyFrames.Add(new EasingDoubleKeyFrame(v[i], KeyTime.FromPercent(t[i]), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        s.BeginAnimation(p, a);
    }
}
// Tap:   Keyframes(BadgeS, new[]{1,0.86,1.05,1}, new[]{0,0.35,0.75,1}, 0.22);
// Reset: Keyframes(BadgeS, new[]{1,1.18,0.96,1}, new[]{0,0.35,0.72,1}, 0.34);
```

### 6.4 Activity monitor

```csharp
sealed class ActivityMonitor {
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromSeconds(25);
    readonly Dictionary<Agent, DateTime> _last = new();
    readonly Dictionary<string, FileSystemWatcher> _w = new();
    string? _probe; // Claude project folder name of the probe dir (excluded)

    public void Start() {                       // idempotent, call at launch + every 10 s
        var h = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dirs = new List<(Agent, string)> { (Agent.Claude, $@"{h}\.claude\projects"), (Agent.Codex, $@"{h}\.codex\sessions") };
        foreach (var b in new[] { "antigravity", "antigravity-cli" })
            foreach (var s in new[] { "conversations", "brain" }) dirs.Add((Agent.Antigravity, $@"{h}\.gemini\{b}\{s}"));
        foreach (var (a, d) in dirs) if (!_w.ContainsKey(d) && Directory.Exists(d)) Watch(a, d);
    }

    void Watch(Agent a, string d) {
        var w = new FileSystemWatcher(d) { IncludeSubdirectories = true, InternalBufferSize = 65536,
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
        FileSystemEventHandler on = (_, e) => {
            if (a == Agent.Claude && _probe != null &&
                Path.GetRelativePath(d, e.FullPath).StartsWith(_probe, StringComparison.OrdinalIgnoreCase)) return;
            lock (_last) _last[a] = DateTime.UtcNow;
        };
        w.Changed += on; w.Created += on; w.Renamed += (s, e) => on(s, e);
        w.Error += (_, _) => { w.Dispose(); _w.Remove(d); };   // recreated by the next Start()
        w.EnableRaisingEvents = true; _w[d] = w;
    }

    public bool IsActive(Agent a) { lock (_last) return _last.TryGetValue(a, out var t) && DateTime.UtcNow - t < ActiveWindow; }
}
// UI: DispatcherTimer 250 ms → state.IsWorking = monitor.IsActive(a) || now < state.PulseUntil
```

---

## 7. About window

Layout: a vertical stack, centered.
- **Window:** 330 wide; the title bar is transparent and hidden.
- **Padding:** top 20, bottom 20, sides 24.
- **Level:** above the pinned dashboard (macOS: `.floating + 1`; WPF: `Topmost = true`, `Owner = dashboard`).

| Element | Size / style | Spacing below |
|---|---|---|
| App icon | 64 × 64 | 10 |
| "AI Quota Monitor" | 14 bold | 4 |
| "Version 1.0.0" | 11, secondary | 12 |
| Link "zorveo.xyz" | 11, system link color; underlined on hover | 8 |
| **Icon row** (5 icons) | see below | 12 |
| "Copyright © 2026 Patrick Imbault. All rights reserved." | 10, secondary, centered, may wrap | — |

The icon row:
- **Content:** Email · GitHub · X · LinkedIn · Reddit, centered horizontally, spacing 10.
- **Hit area:** 24 × 24 per icon. The glyph is **16 × 16**.
- **Glyphs:** monochrome, official brand marks (Simple Icons). Email uses the SF Symbol `envelope.fill`; on Windows use the Fluent `Mail` filled glyph.
- **Idle:** secondary text color.
- **Hover:**
  - the color becomes primary;
  - **scale 1.15** and **translate Y −1**;
  - ease-out **0.15 s**;
  - the cursor becomes a hand.
- **Tooltip:** the network name. The website link's tooltip is the full URL.
- **Click:** opens the URL in the default browser, or in the default mail client for `mailto:`.

### 7.1 Links: single configuration

macOS: `enum AppLinks` in `AgentIcons.swift`. Windows: create one `AppLinks.json` (or a static class) with **exactly** these values:

```json
{
  "website":  { "label": "zorveo.xyz", "url": "https://zorveo.xyz" },
  "clash":    "https://quotas.zorveo.xyz",
  "socials": [
    { "id": "email",    "title": "Email",    "url": "mailto:patrick.imbault@gmail.com" },
    { "id": "github",   "title": "GitHub",   "url": "https://github.com/patimb" },
    { "id": "x",        "title": "X",        "url": "https://x.com/octave_75" },
    { "id": "linkedin", "title": "LinkedIn", "url": "https://www.linkedin.com/in/patrick-imbault/" },
    { "id": "reddit",   "title": "Reddit",   "url": "https://www.reddit.com/user/patimb/" }
  ]
}
```

### 7.2 Brand glyphs

The paths use a 24 × 24 viewBox and the **even-odd** fill rule. They are valid WPF `Path.Data`; prefix `F0 ` for even-odd.

```text
github:   F0 M 12 0.297 C 5.37 0.297 0 5.67 0 12.297 C 0 17.6 3.438 22.097 8.205 23.682 C 8.805 23.795 9.025 23.424 9.025 23.105 C 9.025 22.82 9.015 22.065 9.01 21.065 C 5.672 21.789 4.968 19.455 4.968 19.455 C 4.422 18.07 3.633 17.7 3.633 17.7 C 2.546 16.956 3.717 16.971 3.717 16.971 C 4.922 17.055 5.555 18.207 5.555 18.207 C 6.625 20.042 8.364 19.512 9.05 19.205 C 9.158 18.429 9.467 17.9 9.81 17.6 C 7.145 17.3 4.344 16.268 4.344 11.67 C 4.344 10.36 4.809 9.29 5.579 8.45 C 5.444 8.147 5.039 6.927 5.684 5.274 C 5.684 5.274 6.689 4.952 8.984 6.504 C 9.944 6.237 10.964 6.105 11.984 6.099 C 13.004 6.105 14.024 6.237 14.984 6.504 C 17.264 4.952 18.269 5.274 18.269 5.274 C 18.914 6.927 18.509 8.147 18.389 8.45 C 19.154 9.29 19.619 10.36 19.619 11.67 C 19.619 16.28 16.814 17.295 14.144 17.59 C 14.564 17.95 14.954 18.686 14.954 19.81 C 14.954 21.416 14.939 22.706 14.939 23.096 C 14.939 23.411 15.149 23.786 15.764 23.666 C 20.565 22.092 24 17.592 24 12.297 C 24 5.67 18.627 0.297 12 0.297
x:        F0 M 18.901 1.153 L 22.581 1.153 L 14.541 10.343 L 24 22.846 L 16.594 22.846 L 10.794 15.262 L 4.156 22.846 L 0.474 22.846 L 9.074 13.016 L 0 1.154 L 7.594 1.154 L 12.837 8.086 Z M 17.61 20.644 L 19.649 20.644 L 6.486 3.24 L 4.298 3.24 Z
linkedin: F0 M 20.447 20.452 L 16.893 20.452 L 16.893 14.883 C 16.893 13.555 16.866 11.846 15.041 11.846 C 13.188 11.846 12.905 13.291 12.905 14.785 L 12.905 20.452 L 9.351 20.452 L 9.351 9 L 12.765 9 L 12.765 10.561 L 12.811 10.561 C 13.288 9.661 14.448 8.711 16.181 8.711 C 19.782 8.711 20.448 11.081 20.448 14.166 L 20.448 20.452 Z M 5.337 7.433 C 4.193 7.433 3.274 6.507 3.274 5.368 C 3.274 4.23 4.194 3.305 5.337 3.305 C 6.477 3.305 7.401 4.23 7.401 5.368 C 7.401 6.507 6.476 7.433 5.337 7.433 Z M 7.119 20.452 L 3.555 20.452 L 3.555 9 L 7.119 9 L 7.119 20.452 Z M 22.225 0 L 1.771 0 C 0.792 0 0 0.774 0 1.729 L 0 22.271 C 0 23.227 0.792 24 1.771 24 L 22.222 24 C 23.2 24 24 23.227 24 22.271 L 24 1.729 C 24 0.774 23.2 0 22.222 0 L 22.225 0 Z
reddit:   F0 M 12 0 C 5.373 0 0 5.373 0 12 C 0 15.314 1.343 18.314 3.515 20.485 L 1.229 22.771 C 0.775 23.225 1.097 24 1.738 24 L 12 24 C 18.627 24 24 18.627 24 12 C 24 5.373 18.627 0 12 0 Z M 16.388 3.199 C 17.492 3.199 18.387 4.094 18.387 5.198 C 18.387 6.303 17.492 7.198 16.388 7.198 C 15.442 7.198 14.649 6.541 14.441 5.659 L 14.441 5.661 C 13.294 5.823 12.409 6.811 12.409 8.002 L 12.409 8.009 C 14.185 8.076 15.809 8.576 17.095 9.372 C 17.568 9.009 18.159 8.792 18.802 8.792 C 20.349 8.792 21.604 10.046 21.604 11.594 C 21.604 12.711 20.949 13.675 20.003 14.125 C 19.915 17.381 16.366 20.001 12.006 20.001 C 7.645 20.001 4.101 17.384 4.008 14.131 C 3.054 13.684 2.394 12.716 2.394 11.593 C 2.394 10.045 3.649 8.791 5.197 8.791 C 5.842 8.791 6.436 9.009 6.909 9.376 C 8.184 8.586 9.79 8.085 11.549 8.011 L 11.549 8.001 C 11.549 6.338 12.812 4.967 14.429 4.794 C 14.617 3.883 15.422 3.199 16.388 3.199 Z M 8.303 11.575 C 7.519 11.575 6.844 12.355 6.797 13.372 C 6.75 14.388 7.437 14.801 8.223 14.801 C 9.009 14.801 9.594 14.432 9.641 13.416 C 9.688 12.399 9.088 11.575 8.303 11.575 Z M 15.709 11.575 C 14.923 11.575 14.324 12.399 14.371 13.416 C 14.418 14.433 15.005 14.801 15.789 14.801 C 16.574 14.801 17.262 14.388 17.215 13.372 C 17.169 12.355 16.494 11.575 15.709 11.575 Z M 12.006 15.588 C 11.032 15.588 10.099 15.636 9.236 15.723 C 9.089 15.738 8.995 15.891 9.053 16.028 C 9.536 17.182 10.675 17.992 12.006 17.992 C 13.336 17.992 14.476 17.182 14.959 16.028 C 15.016 15.891 14.922 15.738 14.775 15.723 C 13.912 15.636 12.98 15.588 12.006 15.588 Z
```

```xml
<Button Style="{StaticResource SocialIcon}" ToolTip="GitHub" Tag="https://github.com/patimb">
  <Path Width="16" Height="16" Stretch="Uniform" Data="{StaticResource GitHubGeometry}"
        Fill="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}"/>
</Button>
<!-- SocialIcon style: Width=24 Height=24, Foreground=SystemColors.GrayTextBrush, Cursor=Hand,
     RenderTransformOrigin=0.5,0.5, RenderTransform=TransformGroup(Scale, Translate);
     IsMouseOver → Storyboard 150 ms QuadraticEase EaseOut: Scale 1→1.15, TranslateY 0→-1,
     Foreground → SystemColors.ControlTextBrush. Click → Process.Start(new ProcessStartInfo(url){UseShellExecute=true}) -->
```

### 7.3 Help & User Guide: Clash section (same text on Windows)

> **Clash Your Quotas 🥊**
> Tired of AI quotas? Blow off some steam! Click the boxing gloves to play Clash Your Quotas.
> https://quotas.zorveo.xyz (clickable)
