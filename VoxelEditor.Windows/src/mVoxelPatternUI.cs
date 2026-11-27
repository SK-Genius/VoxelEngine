using System;
using System.IO;
using System.Linq;
using static mVoxelEditorWin;

internal static class mVoxelPatternUI
{
	internal sealed class tState
	{
		internal tText? Directory;
		internal FileInfo[] Files = [];
		internal tInt64 LastScan = -1000;
		internal tText Error = "";
		internal readonly ConditionalWeakTable<mFileWatcher.tFileWatcher, tView> Views = new();
	}

	internal sealed class tView
	{
		internal tReal64 Direction;
		internal tReal64 Angle;
		internal tInt32 LastDirection = tInt32.MinValue;
		internal tInt32 LastAngle = tInt32.MinValue;
	}

	internal static FileInfo[] Files(tWindowState aState)
	{
		var State = aState.Patterns;
		var Directory = aState.Editor.RenderEnv.PatternFileWatcher.File.DirectoryName!;
		var Now = aState.Clock.ElapsedMilliseconds;

		if (State.Directory != Directory || Now - State.LastScan >= 1000)
		{
			State.Files = new DirectoryInfo(Directory)
			.GetFiles("Patterns*.txt")
			.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
			.ToArray();
			
			State.Directory = Directory;
			State.LastScan = Now;
		}

		return State.Files;
	}

	internal static void Select(tWindowState aState, FileInfo aFile)
	{
		ref var Current = ref aState.Editor.RenderEnv;
		
		if (tText.Equals(Current.PatternFileWatcher.File.FullName, aFile.FullName, StringComparison.OrdinalIgnoreCase))
		{
			aState.Patterns.Error = "";
			return;
		}
		
		var Next = Current;
		var Directions = Current.Matrixes.GetLength(0);
		var Angles = Current.Matrixes.GetLength(1);
		var View = aState.Patterns.Views.GetValue(Current.PatternFileWatcher, _ => new());
		
		if (Current.Dir != View.LastDirection)
		{
			View.Direction = Current.Dir / (tReal64)Directions;
		}
		
		if (Current.Angle != View.LastAngle)
		{
			View.Angle = Current.Angle / (tReal64)Math.Max(1, Angles - 1);
		}

		try
		{
			// Parse into new arrays before replacing the active file watcher.
			Next._LoadPatterns(aFile);
			// Keep the intended angle between files with different step counts,
			// so repeated switches do not accumulate camera rounding.
			Next.Dir = (tInt32)Math.Round(View.Direction * Next.Matrixes.GetLength(0));
			Next.Angle = (tInt32)Math.Round(View.Angle * (Next.Matrixes.GetLength(1) - 1));
			Next._Update();
			Next.PatternFileWatcher.SetFile(aFile);
			Next.PatternFileWatcher.HasUpdated = false;
			// All views share the pattern, while preserving their camera orientation.
			Current = Next;
			mVoxelQuadView.PatternChanged(aState, Directions, Angles);
			View.LastDirection = Next.Dir;
			View.LastAngle = Next.Angle;
			aState.Patterns.Error = "";
		}
		catch (Exception Error)
		when (
			Error
			is IOException
			or UnauthorizedAccessException
			or FormatException
			or OverflowException
			or ArgumentException
			or IndexOutOfRangeException
		)
		{
			aState.Patterns.Error = Error.Message;
		}
	}
}