using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace DevilsAdvocate;

/// <summary>Shared drawing for the progress window's charts: inks, text, axis steps and the hover tip.</summary>
internal abstract class Chart : FrameworkElement
{
	protected static readonly Brush Ink = Theme.Brush("Bone");
	protected static readonly Brush Secondary = Theme.Brush("Dim");
	protected static readonly Brush Surface = Theme.Brush("Panel");
	protected static readonly Brush Accent = Theme.Brush("Hot");
	/// <summary>Context series: there to compare against, not to look at first.</summary>
	protected static readonly Brush Muted = Frozen(Color.FromRgb(0x7A, 0x70, 0x64));

	protected static readonly Pen GridPen = FrozenPen(Theme.Brush("GridLine"), 1);
	protected static readonly Pen AxisPen = FrozenPen(Frozen(Color.FromRgb(0x4A, 0x35, 0x30)), 1);
	protected static readonly Pen AccentPen = FrozenPen(Accent, 2);
	protected static readonly Pen MutedPen = FrozenPen(Muted, 2);
	protected static readonly Pen HairPen = FrozenPen(Secondary, 1);
	/// <summary>Targets and thresholds: dashed, in the secondary text colour, never a series colour.</summary>
	protected static readonly Pen ReferencePen = FrozenPen(Secondary, 1.5, dashed: true);
	protected static readonly Pen MarkerPen = FrozenPen(Secondary, 1.5);

	private readonly ToolTip _tip = new() { Placement = PlacementMode.Relative, Style = Theme.Style("Tip") };

	protected Chart()
	{
		SnapsToDevicePixels = true;
		MouseLeave += (_, _) => ShowTip(default, null);
	}

	protected static Brush Frozen(Color color)
	{
		SolidColorBrush brush = new(color);
		brush.Freeze();
		return brush;
	}

	private static Pen FrozenPen(Brush brush, double thickness, bool dashed = false)
	{
		Pen pen = new(brush, thickness) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
		if (dashed)
		{
			// Dash lengths are in multiples of the pen's thickness: about 6 on, 4 off.
			pen.DashStyle = new DashStyle([6 / thickness, 4 / thickness], 0);
			pen.StartLineCap = pen.EndLineCap = pen.DashCap = PenLineCap.Flat;
		}

		pen.Freeze();
		return pen;
	}

	protected FormattedText Label(string text, Brush brush, double size = 11.5, bool bold = false) => new(
		text,
		CultureInfo.InvariantCulture,
		FlowDirection.LeftToRight,
		new Typeface(Theme.BodyFont, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
		size,
		brush,
		VisualTreeHelper.GetDpi(this).PixelsPerDip);

	/// <summary>A round step (1, 2 or 5 times a power of ten) that splits a range into about the wanted number of parts.</summary>
	protected static double NiceStep(double range, int parts)
	{
		if (range <= 0)
			return 1;

		double raw = range / parts;
		double magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
		double fraction = raw / magnitude;
		return (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10) * magnitude;
	}

	/// <summary>A dot with a ring in the surface colour, so it stays readable where it crosses a line.</summary>
	protected static void Dot(DrawingContext dc, Brush fill, Point at, double radius)
	{
		dc.DrawEllipse(Surface, null, at, radius + 2, radius + 2);
		dc.DrawEllipse(fill, null, at, radius, radius);
	}

	/// <summary>Text on a patch of the surface colour, so lines behind it don't strike through the words.</summary>
	protected static void DrawBacked(DrawingContext dc, FormattedText text, Point at)
	{
		dc.DrawRectangle(Surface, null, new Rect(at.X - 3, at.Y - 1, text.Width + 6, text.Height + 2));
		dc.DrawText(text, at);
	}

	protected void ShowTip(Point at, string? text)
	{
		if (text == null)
		{
			_tip.IsOpen = false;
			return;
		}

		_tip.PlacementTarget = this;
		_tip.Content = text;
		_tip.HorizontalOffset = at.X + 16;
		_tip.VerticalOffset = at.Y + 16;
		_tip.IsOpen = true;
	}

	protected static string Seconds(double value) => value.ToString("0.0", CultureInfo.InvariantCulture) + "s";
}

/// <summary>
/// How long runs lasted, in one of three views. Run by run, every logged run is a dot, oldest on the left.
/// Day by day, the bottom axis is the calendar: each day's runs sit in one column, with that day's best
/// picked out. By time played, the bottom axis is the time spent in logged runs so far, so the graph shows
/// what the practice bought. In every view a grey line carries the best so far, and each time milestone is
/// a dashed line across the chart, so the gap up to the next one is plain.
/// </summary>
internal sealed class HistoryChart : Chart
{
	private const double LeftGutter = 46;
	private const double RightGutter = 178;

	/// <summary>
	/// One position along the bottom axis: a single run, or all the runs of one day.
	/// <paramref name="Played"/> is the time spent in logged runs up to the end of this one, in seconds.
	/// </summary>
	private sealed record Column(string Label, DateTime Day, List<int> Runs, int Best, double Played = 0);

	private IReadOnlyList<RunRecord> _runs = [];
	private IReadOnlyList<Milestone> _milestones = [];
	private List<Column> _columns = [];
	private readonly List<double> _xs = [];
	private readonly List<double> _ys = [];
	private HistoryView _view;
	private int _undated;
	private int _selected = -1;
	private int _hover = -1;
	private Rect _plot;
	private double _slot;

	/// <summary>Raised with the run's index when a dot is clicked. In the day view that's the day's best run.</summary>
	public event Action<int>? RunPicked;

	public void Show(IReadOnlyList<RunRecord> runs, IReadOnlyList<Milestone> milestones, int selected, HistoryView view)
	{
		_runs = runs;
		_milestones = milestones;
		_selected = selected;
		_view = view;
		_undated = 0;
		_columns = view switch
		{
			HistoryView.ByDay => Days(),
			HistoryView.ByPlayTime => PlayTime(),
			_ => Enumerable.Range(0, runs.Count).Select(i => new Column((i + 1).ToString(CultureInfo.InvariantCulture), default, [i], i)).ToList(),
		};
		_hover = -1;
		InvalidateVisual();
	}

	/// <summary>The runs that have a date, in the order they were played. A leaderboard best has none.</summary>
	private List<int> Dated()
	{
		List<int> dated = Enumerable.Range(0, _runs.Count).Where(i => _runs[i].FromLeaderboard != true).OrderBy(i => _runs[i].Started).ToList();
		_undated = _runs.Count - dated.Count;
		return dated;
	}

	/// <summary>Every calendar day from the first dated run to the last, including days with no runs, so gaps in play show as gaps.</summary>
	private List<Column> Days()
	{
		List<int> dated = Dated();
		List<Column> days = [];
		if (dated.Count == 0)
			return days;

		DateTime first = dated.Min(i => _runs[i].Started.Date);
		DateTime last = dated.Max(i => _runs[i].Started.Date);
		ILookup<DateTime, int> byDate = dated.ToLookup(i => _runs[i].Started.Date);
		for (DateTime day = first; day <= last; day = day.AddDays(1))
		{
			List<int> runs = byDate[day].ToList();
			days.Add(new Column(day.ToString("d MMM", CultureInfo.InvariantCulture), day, runs, runs.Count > 0 ? runs.MaxBy(i => _runs[i].Time) : -1));
		}

		return days;
	}

	/// <summary>One column per dated run, each carrying the time played in logged runs once it had ended.</summary>
	private List<Column> PlayTime()
	{
		List<Column> columns = [];
		double played = 0;
		foreach (int run in Dated())
		{
			played += _runs[run].Time;
			columns.Add(new Column("", default, [run], run, played));
		}

		return columns;
	}

	protected override void OnRender(DrawingContext dc)
	{
		// Painted so the whole area takes the mouse, not only the marks.
		dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
		_xs.Clear();
		_ys.Clear();
		if (_runs.Count == 0)
			return;

		_plot = new Rect(LeftGutter, 16, Math.Max(10, ActualWidth - LeftGutter - RightGutter), Math.Max(10, ActualHeight - 16 - 24));
		double best = _runs.Max(r => r.Time);
		List<Milestone> marks = _milestones.Where(m => m.Kind == MilestoneKind.Time).OrderBy(m => m.Value).ToList();

		// Room for the best run and for the next two milestones past it, so there's always something to aim at.
		double ahead = marks.Select(m => m.Value).Where(v => v > best).Take(2).DefaultIfEmpty(0).Last();
		double top = Math.Max(best * 1.08, ahead * 1.03);
		double step = NiceStep(top, 5);
		double max = Math.Ceiling(top / step) * step;
		double Y(double seconds) => _plot.Bottom - seconds / max * _plot.Height;

		for (double tick = 0; tick <= max + 0.001; tick += step)
		{
			double y = Math.Round(Y(tick)) + 0.5;
			dc.DrawLine(tick == 0 ? AxisPen : GridPen, new Point(_plot.Left, y), new Point(_plot.Right, y));
			FormattedText text = Label(tick.ToString("0", CultureInfo.InvariantCulture), Secondary);
			dc.DrawText(text, new Point(_plot.Left - 8 - text.Width, y - text.Height / 2));
		}

		DrawMilestones(dc, marks, best, max, Y);

		if (_view != HistoryView.ByRun && _undated > 0)
		{
			FormattedText note = Label($"Not on this graph: {_undated} run{(_undated == 1 ? "" : "s")} from the leaderboard, which {(_undated == 1 ? "has" : "have")} no date", Secondary);
			DrawBacked(dc, note, new Point(_plot.Left + 6, _plot.Top - 12));
		}

		if (_columns.Count == 0)
			return;

		// Where each column sits: equal slots, or along a time axis that ends on a round figure.
		bool byTime = _view == HistoryView.ByPlayTime;
		double timeStep = 0, timeMax = 0;
		if (byTime)
		{
			double total = _columns[^1].Played;
			double[] steps = [60, 120, 300, 600, 900, 1800, 3600, 7200, 10800, 21600, 43200, 86400, 172800, 432000, 864000];
			timeStep = steps.FirstOrDefault(s => total / s <= 8, steps[^1] * Math.Ceiling(total / steps[^1] / 8));
			timeMax = Math.Max(timeStep, Math.Ceiling(total / timeStep) * timeStep);
			_slot = _columns.Count <= 60 ? 12 : _columns.Count <= 200 ? 8 : 4;
			foreach (Column column in _columns)
				_xs.Add(_plot.Left + column.Played / timeMax * _plot.Width);
		}
		else
		{
			_slot = Math.Min(_plot.Width / _columns.Count, _view == HistoryView.ByDay ? 46 : 26);
			for (int column = 0; column < _columns.Count; column++)
				_xs.Add(_plot.Left + (column + 0.5) * _slot);
		}

		foreach (Column column in _columns)
			_ys.Add(column.Best >= 0 ? Y(_runs[column.Best].Time) : double.NaN);

		double X(int column) => _xs[column];
		List<int> played = Enumerable.Range(0, _columns.Count).Where(c => _columns[c].Best >= 0).ToList();

		// The best so far, as steps.
		StreamGeometry record = new();
		using (StreamGeometryContext g = record.Open())
		{
			double soFar = _runs[_columns[played[0]].Best].Time;
			g.BeginFigure(new Point(X(played[0]), Y(soFar)), false, false);
			foreach (int column in played.Skip(1))
			{
				g.LineTo(new Point(X(column), Y(soFar)), true, true);
				soFar = Math.Max(soFar, _runs[_columns[column].Best].Time);
				g.LineTo(new Point(X(column), Y(soFar)), true, true);
			}

			g.LineTo(new Point(byTime ? X(_columns.Count - 1) : Math.Min(_plot.Right, X(_columns.Count - 1) + _slot / 2), Y(soFar)), true, true);
		}

		record.Freeze();
		dc.DrawGeometry(null, MutedPen, record);

		// Every run of a day in grey, then the day's best on top in the accent colour.
		double radius = _slot >= 12 ? 4 : _slot >= 8 ? 3 : 2;
		double small = Math.Max(2, radius - 1.5);
		int bestColumn = played[0];
		Point selectedAt = default;
		bool selectedShown = false;
		foreach (int column in played)
		{
			Column c = _columns[column];
			if (_runs[c.Best].Time > _runs[_columns[bestColumn].Best].Time)
				bestColumn = column;

			foreach (int run in c.Runs)
			{
				Point at = new(X(column), Y(_runs[run].Time));
				if (run != c.Best)
					Dot(dc, Muted, at, small);
				if (run == _selected)
				{
					selectedAt = at;
					selectedShown = true;
				}
			}

			Dot(dc, Accent, new Point(X(column), Y(_runs[c.Best].Time)), radius);
		}

		if (_hover >= 0 && _hover < _columns.Count && _columns[_hover].Best >= 0 && _columns[_hover].Best != _selected)
			dc.DrawEllipse(null, HairPen, new Point(X(_hover), Y(_runs[_columns[_hover].Best].Time)), radius + 4, radius + 4);
		if (selectedShown)
			dc.DrawEllipse(null, new Pen(Ink, 2), selectedAt, radius + 4, radius + 4);

		// One direct label: the best run on the graph.
		double bestTime = _runs[_columns[bestColumn].Best].Time;
		FormattedText bestText = Label("Best " + Seconds(bestTime), Ink, bold: true);
		double bestX = Math.Clamp(X(bestColumn) - bestText.Width / 2, _plot.Left + 2, _plot.Right - bestText.Width - 2);
		DrawBacked(dc, bestText, new Point(bestX, Math.Max(0, Y(bestTime) - radius - 8 - bestText.Height)));

		if (byTime)
		{
			// Time played along the bottom, in round steps.
			for (double tick = 0; tick <= timeMax + 0.001; tick += timeStep)
			{
				double x = _plot.Left + tick / timeMax * _plot.Width;
				dc.DrawLine(AxisPen, new Point(Math.Round(x) + 0.5, _plot.Bottom), new Point(Math.Round(x) + 0.5, _plot.Bottom + 4));
				FormattedText text = Label(Length(tick), Secondary);
				dc.DrawText(text, new Point(Math.Clamp(x - text.Width / 2, _plot.Left, _plot.Right - text.Width), _plot.Bottom + 6));
			}

			return;
		}

		// Run numbers, or dates, along the bottom: the first, the last where there's room, and round steps between.
		double every = Math.Max(1, NiceStep(_columns.Count, 8));
		double lastRight = double.MinValue;
		for (int column = 0; column < _columns.Count; column++)
		{
			bool wanted = column == 0 || (_view == HistoryView.ByDay ? column % every == 0 || column == _columns.Count - 1 : (column + 1) % every == 0);
			if (!wanted)
				continue;

			FormattedText text = Label(_columns[column].Label, Secondary);
			double x = X(column) - text.Width / 2;
			if (x < lastRight + 8)
				continue;
			dc.DrawText(text, new Point(x, _plot.Bottom + 6));
			lastRight = x + text.Width;
		}
	}

	/// <summary>A length of play as an axis label or in a sentence: 0, 45m, 2h, 1h 30m; under a minute, seconds.</summary>
	private static string Length(double seconds)
	{
		TimeSpan span = TimeSpan.FromSeconds(Math.Round(seconds));
		if (span.TotalSeconds < 1)
			return "0";
		if (span.TotalMinutes < 1)
			return $"{span.Seconds}s";
		int hours = (int)span.TotalHours;
		return hours == 0 ? $"{span.Minutes}m" : span.Minutes == 0 ? $"{hours}h" : $"{hours}h {span.Minutes}m";
	}

	private void DrawMilestones(DrawingContext dc, List<Milestone> marks, double best, double max, Func<double, double> y)
	{
		List<Milestone> shown = marks.Where(m => m.Value <= max).ToList();
		foreach (Milestone m in shown)
		{
			double lineY = Math.Round(y(m.Value)) + 0.5;
			dc.DrawLine(ReferencePen, new Point(_plot.Left, lineY), new Point(_plot.Right, lineY));
		}

		// Name the next milestone first, then whichever others have room beside their line.
		Milestone? next = shown.FirstOrDefault(m => m.Value > best);
		List<double> taken = [];
		foreach (Milestone m in shown.OrderBy(m => ReferenceEquals(m, next) ? 0 : 1).ThenByDescending(m => m.Value))
		{
			double lineY = y(m.Value);
			if (taken.Any(t => Math.Abs(t - lineY) < 14))
				continue;

			taken.Add(lineY);
			bool isNext = ReferenceEquals(m, next);
			FormattedText text = Label(m.DisplayName, isNext ? Ink : Secondary, bold: isNext);
			text.MaxTextWidth = RightGutter - 12;
			text.MaxLineCount = 1;
			text.Trimming = TextTrimming.CharacterEllipsis;
			dc.DrawText(text, new Point(_plot.Right + 8, lineY - text.Height / 2));
		}
	}

	private int ColumnAt(Point p)
	{
		if (_xs.Count == 0 || _xs.Count != _columns.Count || _ys.Count != _columns.Count || _slot <= 0 || p.X < _plot.Left - 6 || p.Y < _plot.Top - 12 || p.Y > _plot.Bottom + 4)
			return -1;

		if (_view != HistoryView.ByPlayTime)
		{
			int index = (int)((p.X - _plot.Left) / _slot);
			return p.X >= _plot.Left && index < _columns.Count ? index : -1;
		}

		// Along the time axis runs aren't evenly spaced: take the nearest dot, if it's close enough to mean it.
		int nearest = -1;
		double closest = 16 * 16;
		for (int column = 0; column < _columns.Count; column++)
		{
			double dx = _xs[column] - p.X, dy = _ys[column] - p.Y;
			if (dx * dx + dy * dy < closest)
			{
				closest = dx * dx + dy * dy;
				nearest = column;
			}
		}

		return nearest;
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		Point p = e.GetPosition(this);
		int index = ColumnAt(p);
		if (index != _hover)
		{
			_hover = index;
			InvalidateVisual();
		}

		Cursor = index >= 0 && _columns[index].Best >= 0 ? Cursors.Hand : null;
		ShowTip(p, index >= 0 ? Describe(_columns[index]) : null);
	}

	private string Describe(Column column)
	{
		if (_view != HistoryView.ByDay)
		{
			RunRecord run = _runs[column.Best];
			string accuracy = run.DaggersFired > 0 ? $", {100.0 * run.DaggersHit / run.DaggersFired:0.0}% accuracy" : "";
			string after = _view == HistoryView.ByPlayTime ? $"\nAfter {Length(column.Played)} of logged play" : "";
			return $"Run {column.Best + 1}, {run.When}\n{Seconds(run.Time)}, {run.Gems} gems{accuracy}{after}";
		}

		string day = column.Day.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
		if (column.Best < 0)
			return $"{day}\nNo runs";

		double[] times = column.Runs.Select(i => _runs[i].Time).OrderBy(t => t).ToArray();
		double median = times.Length % 2 == 1 ? times[times.Length / 2] : (times[times.Length / 2 - 1] + times[times.Length / 2]) / 2;
		return times.Length == 1
			? $"{day}\n1 run: {Seconds(times[0])}"
			: $"{day}\n{times.Length} runs\nBest {Seconds(times[^1])}, median {Seconds(median)}";
	}

	protected override void OnMouseLeave(MouseEventArgs e)
	{
		if (_hover >= 0)
		{
			_hover = -1;
			InvalidateVisual();
		}
	}

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		int index = ColumnAt(e.GetPosition(this));
		if (index >= 0 && _columns[index].Best >= 0)
			RunPicked?.Invoke(_columns[index].Best);
	}
}

/// <summary>
/// One run's gems against time, with the best run behind it in grey. Milestone targets are overlaid:
/// gem targets at time marks as a dashed pace line, and level or gem deadlines as diamonds.
/// Above the dashed line is ahead of the target; below it is behind.
/// </summary>
internal sealed class RunChart : Chart
{
	private const double LeftGutter = 46;

	private RunRecord? _run;
	private RunRecord? _best;
	private List<(Milestone Milestone, double Seconds, double Gems)> _pace = [];
	private List<(Milestone Milestone, double Seconds, double Gems)> _deadlines = [];
	private Rect _plot;
	private double _xMax = 1, _yMax = 1;
	private double _hoverSeconds = -1;

	public void Show(RunRecord? run, RunRecord? best, IReadOnlyList<Milestone> milestones)
	{
		_run = run;
		_best = ReferenceEquals(best, run) ? null : best;
		_pace = Points(milestones, time: true);
		_deadlines = Points(milestones, time: false);
		InvalidateVisual();
	}

	private static List<(Milestone, double, double)> Points(IReadOnlyList<Milestone> milestones, bool time) => milestones
		.Where(m => (m.Kind == MilestoneKind.Time) == time && m.TargetPoint != null)
		.Select(m => (m, m.TargetPoint!.Value.Seconds, m.TargetPoint!.Value.Gems))
		.OrderBy(p => p.Item2)
		.ToList();

	private Point At(double seconds, double gems) => new(_plot.Left + seconds / _xMax * _plot.Width, _plot.Bottom - gems / _yMax * _plot.Height);

	protected override void OnRender(DrawingContext dc)
	{
		dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
		if (_run == null)
			return;

		_plot = new Rect(LeftGutter, 34, Math.Max(10, ActualWidth - LeftGutter - 28), Math.Max(10, ActualHeight - 34 - 24));

		// Wide enough for both runs and for the next target after them, so what was coming is in view.
		double end = Math.Max(_run.Time, _best?.Time ?? 0);
		double nextTarget = _pace.Select(p => p.Seconds).Where(t => t > end).DefaultIfEmpty(0).First();
		double xTop = Math.Max(end * 1.04, nextTarget * 1.02);
		double xStep = NiceStep(xTop, 8);
		_xMax = Math.Ceiling(xTop / xStep) * xStep;

		double yTop = Math.Max(_run.Gems, _best?.Gems ?? 0);
		foreach ((_, double seconds, double gems) in _pace.Concat(_deadlines))
		{
			if (seconds <= _xMax)
				yTop = Math.Max(yTop, gems);
		}

		yTop = Math.Max(10, yTop * 1.08);
		double yStep = NiceStep(yTop, 5);
		_yMax = Math.Ceiling(yTop / yStep) * yStep;

		for (double tick = 0; tick <= _yMax + 0.001; tick += yStep)
		{
			double y = Math.Round(At(0, tick).Y) + 0.5;
			dc.DrawLine(tick == 0 ? AxisPen : GridPen, new Point(_plot.Left, y), new Point(_plot.Right, y));
			FormattedText text = Label(tick.ToString("0", CultureInfo.InvariantCulture), Secondary);
			dc.DrawText(text, new Point(_plot.Left - 8 - text.Width, y - text.Height / 2));
		}

		for (double tick = 0; tick <= _xMax + 0.001; tick += xStep)
		{
			FormattedText text = Label(tick.ToString("0", CultureInfo.InvariantCulture) + "s", Secondary);
			dc.DrawText(text, new Point(At(tick, 0).X - text.Width / 2, _plot.Bottom + 6));
		}

		dc.PushClip(new RectangleGeometry(new Rect(_plot.Left, _plot.Top - 8, _plot.Width + 8, _plot.Height + 12)));

		List<(Milestone Milestone, double Seconds, double Gems)> pace = _pace.Where(p => p.Seconds <= _xMax).ToList();
		for (int i = 1; i < pace.Count; i++)
			dc.DrawLine(ReferencePen, At(pace[i - 1].Seconds, pace[i - 1].Gems), At(pace[i].Seconds, pace[i].Gems));

		if (_best != null)
			dc.DrawGeometry(null, MutedPen, Curve(_best));
		dc.DrawGeometry(null, AccentPen, Curve(_run));

		foreach ((_, double seconds, double gems) in pace)
			dc.DrawEllipse(Surface, MarkerPen, At(seconds, gems), 3.5, 3.5);
		foreach ((_, double seconds, double gems) in _deadlines.Where(d => d.Seconds <= _xMax))
			Diamond(dc, At(seconds, gems), 5);

		if (_best != null)
			Dot(dc, Muted, At(_best.Time, _best.Gems), 3);
		Point last = At(_run.Time, _run.Gems);
		Dot(dc, Accent, last, 4);
		dc.Pop();

		// One direct label: where this run ended.
		FormattedText endText = Label($"{Seconds(_run.Time)}, {_run.Gems} gems", Ink, bold: true);
		// Kept off the other lines: under the dot when the best run passes above it, otherwise up and to
		// the left, since this run's own line arrives from below and the targets carry on to the right.
		bool under = _best?.GemsAt(_run.Time) is int bestThen && bestThen > _run.Gems && last.Y + 10 + endText.Height < _plot.Bottom;
		double endX = under
			? Math.Min(last.X + 10, ActualWidth - endText.Width - 4)
			: last.X - 8 - endText.Width >= _plot.Left ? last.X - 8 - endText.Width : last.X + 10;
		double endY = under ? last.Y + 10 : Math.Max(_plot.Top - 8, last.Y - endText.Height - 14);
		DrawBacked(dc, endText, new Point(endX, endY));

		DrawLegend(dc);
		DrawHover(dc);
	}

	private StreamGeometry Curve(RunRecord run)
	{
		StreamGeometry geometry = new();
		using (StreamGeometryContext g = geometry.Open())
		{
			// A run known only by its totals has no curve to draw: just its end point.
			int whole = Math.Min(run.GemsBySecond.Length - 1, (int)run.Time);
			if (whole < 0)
			{
				g.BeginFigure(At(run.Time, run.Gems), false, false);
				g.LineTo(At(run.Time, run.Gems), true, true);
				geometry.Freeze();
				return geometry;
			}

			g.BeginFigure(At(0, run.GemsBySecond[0]), false, false);
			for (int second = 1; second <= whole; second++)
				g.LineTo(At(second, run.GemsBySecond[second]), true, true);
			g.LineTo(At(run.Time, run.Gems), true, true);
		}

		geometry.Freeze();
		return geometry;
	}

	private static void Diamond(DrawingContext dc, Point at, double size)
	{
		StreamGeometry geometry = new();
		using (StreamGeometryContext g = geometry.Open())
		{
			g.BeginFigure(new Point(at.X, at.Y - size), true, true);
			g.LineTo(new Point(at.X + size, at.Y), true, true);
			g.LineTo(new Point(at.X, at.Y + size), true, true);
			g.LineTo(new Point(at.X - size, at.Y), true, true);
		}

		geometry.Freeze();
		dc.DrawGeometry(Surface, MarkerPen, geometry);
	}

	private void DrawLegend(DrawingContext dc)
	{
		double x = _plot.Left;
		const double y = 10;

		void Entry(string name, Action<double> key)
		{
			key(x);
			FormattedText text = Label(name, Secondary);
			dc.DrawText(text, new Point(x + 26, y - text.Height / 2));
			x += 26 + text.Width + 22;
		}

		Entry("This run", left => dc.DrawLine(AccentPen, new Point(left, y), new Point(left + 20, y)));
		if (_best != null)
			Entry("Best run", left => dc.DrawLine(MutedPen, new Point(left, y), new Point(left + 20, y)));
		if (_pace.Count > 0)
		{
			Entry("Gem target at each time mark", left =>
			{
				dc.DrawLine(ReferencePen, new Point(left, y), new Point(left + 20, y));
				dc.DrawEllipse(Surface, MarkerPen, new Point(left + 10, y), 3.5, 3.5);
			});
		}

		if (_deadlines.Count > 0)
			Entry("Deadline for a level or gem count", left => Diamond(dc, new Point(left + 10, y), 5));
	}

	private void DrawHover(DrawingContext dc)
	{
		if (_run == null || _hoverSeconds < 0)
			return;

		double x = Math.Round(At(_hoverSeconds, 0).X) + 0.5;
		dc.DrawLine(HairPen, new Point(x, _plot.Top), new Point(x, _plot.Bottom));
		if (_best?.GemsAt(_hoverSeconds) is int bestGems)
			Dot(dc, Muted, At(_hoverSeconds, bestGems), 3);
		if (_run.GemsAt(_hoverSeconds) is int gems)
			Dot(dc, Accent, At(_hoverSeconds, gems), 4);
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		Point p = e.GetPosition(this);
		if (_run == null || p.X < _plot.Left || p.X > _plot.Right || p.Y < _plot.Top - 8 || p.Y > _plot.Bottom + 4)
		{
			OnMouseLeave(e);
			ShowTip(p, null);
			return;
		}

		double seconds = Math.Round((p.X - _plot.Left) / _plot.Width * _xMax);

		// Close to a target: land on it, and say how the run compared.
		(Milestone Milestone, double Seconds, double Gems)? target = null;
		foreach ((Milestone Milestone, double Seconds, double Gems) candidate in _pace.Concat(_deadlines))
		{
			double distance = Math.Abs(At(candidate.Seconds, 0).X - p.X);
			if (distance <= 8 && (target == null || distance < Math.Abs(At(target.Value.Seconds, 0).X - p.X)))
				target = candidate;
		}

		if (target != null)
			seconds = target.Value.Seconds;

		List<string> lines = [seconds.ToString("0", CultureInfo.InvariantCulture) + "s"];
		int? gems = _run.GemsAt(seconds);
		lines.Add(Describe("This run", _run, seconds));
		if (_best != null)
			lines.Add(Describe("Best run", _best, seconds));
		if (target != null)
		{
			string difference = gems is int have ? $" ({have - target.Value.Gems:+0;-0;0} for this run)" : "";
			lines.Add($"{target.Value.Milestone.DisplayName}: {target.Value.Gems:0} gems by {target.Value.Seconds:0}s{difference}");
		}

		if (seconds != _hoverSeconds)
		{
			_hoverSeconds = seconds;
			InvalidateVisual();
		}

		ShowTip(p, string.Join("\n", lines));
	}

	private static string Describe(string which, RunRecord run, double seconds) =>
		run.GemsAt(seconds) is int gems ? $"{which}: {gems} gems"
		: seconds > run.Time ? $"{which} ended at {Seconds(run.Time)}"
		: $"{which}: only its final {run.Gems} gems are known";

	protected override void OnMouseLeave(MouseEventArgs e)
	{
		if (_hoverSeconds >= 0)
		{
			_hoverSeconds = -1;
			InvalidateVisual();
		}
	}
}

/// <summary>
/// Where runs end, against the spawn schedule. Time runs left to right; every spawn is a faint line,
/// and every death is a dot at the moment it happened, stacked where deaths fall close together.
/// The stretch after the spawn that precedes the most deaths is shaded and named.
/// </summary>
internal sealed class DeathChart : Chart
{
	private static readonly Brush Band = Frozen(Color.FromArgb(0x26, 0xFF, 0x34, 0x20));
	private static readonly Pen SelectedPen = new(Ink, 2);

	private IReadOnlyList<RunRecord> _runs = [];
	private IReadOnlyList<SpawnGroup> _groups = [];
	private Point[] _dots = [];
	private int _selected = -1;
	private int _hover = -1;
	private Rect _plot;
	private double _xMax = 1;
	private double _radius = 4;

	/// <summary>Raised with the run's index when a dot is clicked.</summary>
	public event Action<int>? RunPicked;

	public void Show(IReadOnlyList<RunRecord> runs, IReadOnlyList<SpawnGroup> groups, int selected)
	{
		_runs = runs;
		_groups = groups;
		_selected = selected;
		InvalidateVisual();
	}

	private double X(double seconds) => _plot.Left + seconds / _xMax * _plot.Width;

	protected override void OnRender(DrawingContext dc)
	{
		dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
		if (_runs.Count == 0)
			return;

		_plot = new Rect(16, 30, Math.Max(10, ActualWidth - 44), Math.Max(10, ActualHeight - 30 - 24));

		// Wide enough for the longest run and the spawn that would have come next.
		double end = _runs.Max(r => r.Time);
		double next = _groups.Select(g => (double)g.Time).Where(t => t > end).DefaultIfEmpty(0).First();
		double top = Math.Max(end * 1.04, next * 1.02);
		double step = NiceStep(top, 10);
		_xMax = Math.Ceiling(top / step) * step;

		List<SpawnGroup> shown = _groups.Where(g => g.Time <= _xMax).ToList();
		DrawDeadliest(dc, shown);

		foreach (SpawnGroup group in shown)
		{
			double x = Math.Round(X(group.Time)) + 0.5;
			dc.DrawLine(GridPen, new Point(x, _plot.Top), new Point(x, _plot.Bottom));
			dc.DrawLine(HairPen, new Point(x, _plot.Bottom - 5), new Point(x, _plot.Bottom));
		}

		dc.DrawLine(AxisPen, new Point(_plot.Left, Math.Round(_plot.Bottom) + 0.5), new Point(_plot.Right, Math.Round(_plot.Bottom) + 0.5));
		for (double tick = 0; tick <= _xMax + 0.001; tick += step)
		{
			FormattedText text = Label(tick.ToString("0", CultureInfo.InvariantCulture) + "s", Secondary);
			dc.DrawText(text, new Point(X(tick) - text.Width / 2, _plot.Bottom + 6));
		}

		Place();
		for (int i = 0; i < _dots.Length; i++)
			Dot(dc, Accent, _dots[i], _radius);
		if (_hover >= 0 && _hover < _dots.Length && _hover != _selected)
			dc.DrawEllipse(null, HairPen, _dots[_hover], _radius + 4, _radius + 4);
		if (_selected >= 0 && _selected < _dots.Length)
			dc.DrawEllipse(null, SelectedPen, _dots[_selected], _radius + 4, _radius + 4);
	}

	/// <summary>Shades the stretch after the spawn that came before the most deaths, and names it.</summary>
	private void DrawDeadliest(DrawingContext dc, List<SpawnGroup> shown)
	{
		if (shown.Count == 0)
		{
			FormattedText none = Label("Spawn times will be drawn once Devil Daggers has been found with this app open.", Secondary);
			dc.DrawText(none, new Point(_plot.Left, 8));
			return;
		}

		int[] deaths = new int[_groups.Count];
		foreach (RunRecord run in _runs)
		{
			int index = SpawnSchedule.LastBefore(_groups, run.Time);
			if (index >= 0)
				deaths[index]++;
		}

		int worst = Array.IndexOf(deaths, deaths.Max());
		if (worst < 0 || worst >= shown.Count || deaths[worst] < 2)
		{
			FormattedText even = Label("No spawn stands out yet: no two runs ended after the same one.", Secondary);
			dc.DrawText(even, new Point(_plot.Left, 8));
			return;
		}

		SpawnGroup group = _groups[worst];
		double left = X(group.Time);
		double right = worst + 1 < _groups.Count ? Math.Min(_plot.Right, X(_groups[worst + 1].Time)) : _plot.Right;
		dc.DrawRectangle(Band, null, new Rect(left, _plot.Top, Math.Max(2, right - left), _plot.Height));

		FormattedText text = Label($"Most deaths: after {group.Time:0}s {SpawnSchedule.Describe(group)} ({deaths[worst]} of {_runs.Count})", Ink, bold: true);
		text.MaxTextWidth = Math.Max(40, _plot.Width);
		text.MaxLineCount = 1;
		text.Trimming = TextTrimming.CharacterEllipsis;
		dc.DrawText(text, new Point(Math.Clamp(left, _plot.Left, Math.Max(_plot.Left, _plot.Right - text.Width)), 8));
	}

	/// <summary>
	/// Puts each death at its own time and stacks it above earlier deaths it would otherwise cover.
	/// Dots shrink, and then the stacks squeeze, if that's what it takes to fit the tallest stack.
	/// </summary>
	private void Place()
	{
		int[] order = Enumerable.Range(0, _runs.Count).OrderBy(i => _runs[i].Time).ToArray();
		int[] level = new int[_runs.Count];
		int levels = 1;
		foreach (double radius in new[] { 4.0, 3.0, 2.0 })
		{
			_radius = radius;
			List<double> lastX = [];
			foreach (int i in order)
			{
				double x = X(_runs[i].Time);
				int free = lastX.FindIndex(taken => x - taken >= 2 * radius + 1);
				if (free < 0)
				{
					free = lastX.Count;
					lastX.Add(x);
				}
				else
				{
					lastX[free] = x;
				}

				level[i] = free;
			}

			levels = lastX.Count;
			if (levels * (2 * radius + 1) + 3 <= _plot.Height)
				break;
		}

		double rise = Math.Min(2 * _radius + 1, (_plot.Height - 2 * _radius - 3) / Math.Max(1, levels - 1));
		_dots = new Point[_runs.Count];
		for (int i = 0; i < _runs.Count; i++)
			_dots[i] = new Point(X(_runs[i].Time), _plot.Bottom - _radius - 3 - level[i] * rise);
	}

	private int DotAt(Point p)
	{
		int nearest = -1;
		double best = 12 * 12;
		for (int i = 0; i < _dots.Length; i++)
		{
			double distance = (_dots[i] - p).LengthSquared;
			if (distance < best)
			{
				best = distance;
				nearest = i;
			}
		}

		return nearest;
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		Point p = e.GetPosition(this);
		int index = DotAt(p);
		if (index != _hover)
		{
			_hover = index;
			InvalidateVisual();
		}

		Cursor = index >= 0 ? Cursors.Hand : null;
		if (index >= 0)
		{
			RunRecord run = _runs[index];
			int before = SpawnSchedule.LastBefore(_groups, run.Time);
			string after = before >= 0
				? $"\n{Seconds(run.Time - _groups[before].Time)} after {SpawnSchedule.Describe(_groups[before])} spawned at {_groups[before].Time:0}s"
				: "";
			ShowTip(p, $"Run {index + 1}, {run.When}\nDied at {Seconds(run.Time)} with {run.Gems} gems{after}");
			return;
		}

		// Away from the dots, name the spawn line under the pointer.
		SpawnGroup? near = p.Y >= _plot.Top && p.Y <= _plot.Bottom + 8
			? _groups.Where(g => g.Time <= _xMax && Math.Abs(X(g.Time) - p.X) <= 4).OrderBy(g => Math.Abs(X(g.Time) - p.X)).FirstOrDefault()
			: null;
		ShowTip(p, near != null ? $"{near.Time:0}s: {SpawnSchedule.Describe(near)}" : null);
	}

	protected override void OnMouseLeave(MouseEventArgs e)
	{
		if (_hover >= 0)
		{
			_hover = -1;
			InvalidateVisual();
		}
	}

	protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
	{
		int index = DotAt(e.GetPosition(this));
		if (index >= 0)
			RunPicked?.Invoke(index);
	}
}
