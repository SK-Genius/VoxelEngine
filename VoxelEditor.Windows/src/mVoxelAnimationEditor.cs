using System;
using System.Globalization;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelAnimationEditor
{
	internal sealed class tState
	{
		internal required mVoxelAnimation.tClip Clip;
		internal tInt32 Index;
		internal tBool Playing;
		internal tBool ShowTimeline = true;
		internal tReal64 Started;
		internal tInt32 StartFrame;
		internal tInt32 Onion = 2;
		internal tText Fps = "5";
		internal tText Reference = "0";
		internal tText Error = "";
		internal tInt64 GhostStamp = -1;
		internal mVoxelReferences.tReference[] Ghosts = [];
	}
	internal sealed record tSnapshot(mVoxelOctree.tTree[] Frames, tNat8[] References, tReal32 Fps, mVoxelAnimation.tMode Mode, mVoxelAnimation.tOrigin Origin, tInt32 Index);
	internal static tInt32 Height(tWindowState aState) => aState.Animation is not { ShowTimeline: true } || aState.Scene != null ? 0 : 184;
	internal static void AdvanceScene(tWindowState aState, tReal64? aTime = null)
	{
		if (aState.Scene is not { } Scene) { return; }
		var Time = aTime ?? aState.Clock.Elapsed.TotalSeconds;
		
		foreach (var (Id, Linked) in Scene.Linked)
		{
			if (Linked.Animation is not { } Clip) { continue; }
			if (Linked.AnimationStarted < 0) { Linked.AnimationStarted = Time; }
			var Index = Clip.FrameAt(Time - Linked.AnimationStarted);
			if (Index == Linked.FrameIndex) { continue; }
			Linked.FrameIndex = Index;
			Linked.Voxels = Clip.Frames[Index].Voxels;
			Linked.Blocks.Clear();
			Linked.Bounds.Clear();
			Linked.RenderBlocks.Clear();
			Linked.HeightCuts.Clear();
			Scene.KnownBounds.Clear();
			Scene.ExpandedStamp = null;
			Scene.LightingStamp = 0;
			
			if (Scene.GroupLibrary?.Nodes.TryGetValue(Id, out var Node) == true) {
				Scene.GroupLibrary.Nodes[Id] = Node with {
					Voxels = Linked.Voxels
				};
			}
		}
	}
	internal static void Store(tWindowState aState)
	{
		if (aState.Animation is not { } A) { return; }
		var Source = mVoxelSelection.Merged(aState);
		A.Clip.Frames[A.Index].Voxels = Source;
		var Edge = A.Clip.Frames.Max(F => F.Voxels.GetLength(0));
		
		foreach (var Frame in A.Clip.Frames)
		{
			if (Frame.Voxels.GetLength(0) != Edge)
			{
				var Next = mVoxelSprite.Create(Edge);
				var Size = Frame.Voxels.GetSize();
				
				for (var X = 0; X < Size.X; X++) {
					for (var Y = 0; Y < Size.Y; Y++) {
						for (var Z = 0; Z < Size.Z; Z++) {
							Next[X, Y, Z] = Frame.Voxels[X, Y, Z];
						}
					}
				}
				
				Frame.Voxels = Next;
			}
			
			ShareCustomColors(Source, Frame.Voxels);
		}
		
		if (Source.GetLength(0) != Edge) {
			aState.Editor.TargetBlock = A.Clip.Frames[A.Index].Voxels;
			aState.Selection = new();
		}
	}
	
	internal static tSnapshot?
	Capture(
		tWindowState aState,
		tSnapshot? aPrevious
	) {
		if (aState.Animation is not { } A) {
			return null;
		}
		
		Store(aState);
		
		return new(
			A.Clip.Frames.Select(
				(F, I) => mVoxelOctree.tTree.Capture(
					F.Voxels,
					(
						I < (aPrevious?.Frames.Length ?? 0)
						? aPrevious!.Frames[I]
						: null
					)
				)
			).ToArray(),
			A.Clip.Frames.Select(
				F => F.Reference
			).ToArray(),
			A.Clip.FramesPerSecond,
			A.Clip.Mode,
			A.Clip.Origin,
			A.Index
		);
	}
	
	internal static tBool
	Same(
		tSnapshot? aBefore,
		tSnapshot? aAfter
	) => aBefore == null
	? aAfter == null
	: (
		aAfter != null &&
		aBefore.Fps == aAfter.Fps &&
		aBefore.Mode == aAfter.Mode &&
		aBefore.Origin == aAfter.Origin &&
		aBefore.References.SequenceEqual(aAfter.References) &&
		aBefore.Frames.Length == aAfter.Frames.Length &&
		aBefore.Frames.Zip(
			aAfter.Frames
		).All(
			P => P.First.Same(P.Second)
		)
	);
	
	internal static void
	Restore(
		tWindowState aState,
		tSnapshot? aSnapshot
	) {
		if (aSnapshot == null) {
			aState.Animation = null;
			return;
		}
		
		var Clip = new mVoxelAnimation.tClip {
			FramesPerSecond = aSnapshot.Fps,
			Mode = aSnapshot.Mode,
			Origin = aSnapshot.Origin,
		};
		
		for (var I = 0; I < aSnapshot.Frames.Length; I++) {
			Clip.Frames.Add(
				new() {
					Voxels = aSnapshot.Frames[I].ToArray(),
					Reference = aSnapshot.References[I]
				}
			);
		}
		
		aState.Animation = new() {
			Clip = Clip,
			Index = aSnapshot.Index,
			ShowTimeline = aState.Animation?.ShowTimeline ?? aSnapshot.Frames.Length > 1,
			Fps = Clip.FramesPerSecond.ToString(CultureInfo.InvariantCulture),
			Reference = Clip.Frames[aSnapshot.Index].Reference.ToString()
		};
	}
	
	internal static void Convert(tWindowState aState)
	{
		if (aState.Animation is { } Animation) { Animation.ShowTimeline = true; return; }
		mVoxelEditorFiles.CancelInteraction(aState);
		mVoxelHistory.Begin(aState);
		aState.Animation = new() { Clip = mVoxelAnimation.Create(mVoxelSelection.Merged(aState)) };
		mVoxelHistory.Commit(aState);
	}
	internal static void Select(tWindowState aState, tInt32 aIndex, tBool aPlayback = false)
	{
		mVoxelProcedural.Apply(aState);
		if (aState.Procedural.Draft != null) { return; }
		if (aState.Animation is not { } A) { return; }
		aIndex = Math.Clamp(aIndex, 0, A.Clip.Frames.Count - 1);
		if (!aPlayback) { A.Playing = false; }
		if (aIndex == A.Index) { return; }
		mVoxelEditorFiles.CancelInteraction(aState);
		Store(aState);
		A.Index = aIndex;
		A.Reference = A.Clip.Frames[aIndex].Reference.ToString();
		aState.Editor.TargetBlock = A.Clip.Frames[aIndex].Voxels;
		aState.Selection = new();
		A.GhostStamp = -1;
	}
	internal static void Change(tWindowState aState, Action<tState> aChange)
	{
		mVoxelProcedural.Apply(aState);
		if (aState.Procedural.Draft != null) { return; }
		mVoxelEditorFiles.CancelInteraction(aState);
		mVoxelHistory.Begin(aState);
		if (aState.Animation is { } A) { A.Playing = false; aChange(A); A.GhostStamp = -1; }
		mVoxelHistory.Commit(aState);
	}
	
	internal static void
	Insert(
		tWindowState aState,
		tBool aCopy
	) {
		Change(
			aState,
			A => {
				Store(aState);
				var At = A.Index + 1;
				
				for (var I = At; I < A.Clip.Frames.Count; I++) {
					var F = A.Clip.Frames[I];
					
					if (F.Reference > 0 && I - F.Reference < At) {
						F.Reference = (
							F.Reference == 255
							? (tNat8)0
							: (tNat8)(F.Reference + 1)
						);
					}
				}
				
				var Voxels = (
					aCopy
					? CloneVoxels(A.Clip.Frames[A.Index].Voxels)
					: mVoxelSprite.Create(aState.Editor.TargetBlock.GetSize())
				);
				
				ShareCustomColors(aState.Editor.TargetBlock, Voxels);
				
				A.Clip.Frames.Insert(
					At,
					new() {
						Voxels = Voxels,
						Reference = 1,
					}
				);
				
				A.Index = At;
				A.Reference = "1";
				
				aState.Editor.TargetBlock = Voxels;
				aState.Selection = new();
			}
		);
	}
	
	internal static void Delete(tWindowState aState)
	{
		if (aState.Animation is not { Clip.Frames.Count: > 1 }) { return; }
		
		Change(
			aState,
			A =>
			{
				var At = A.Index;
				for (var I = At + 1; I < A.Clip.Frames.Count; I++) { var F = A.Clip.Frames[I]; if (F.Reference == 0) { continue; } var Base = I - F.Reference; if (Base == At) { F.Reference = 0; } else if (Base < At) { F.Reference--; } }
				A.Clip.Frames.RemoveAt(At);
				A.Index = Math.Min(At, A.Clip.Frames.Count - 1);
				A.Reference = A.Clip.Frames[A.Index].Reference.ToString();
				aState.Editor.TargetBlock = A.Clip.Frames[A.Index].Voxels;
				aState.Selection = new();
			}
		);
	}
	internal static void Tick(tWindowState aState)
	{
		if (aState.Animation is not { Playing: true } A || aState.File.Dialog != mVoxelEditorFiles.tDialog.None) { return; }
		var Time = (aState.Clock.Elapsed.TotalSeconds - A.Started) + A.StartFrame / (tReal64)A.Clip.FramesPerSecond;
		Select(aState, A.Clip.FrameAt(Time), true);
		if (A.Clip.Mode == mVoxelAnimation.tMode.Single && Time * A.Clip.FramesPerSecond >= A.Clip.Frames.Count - 1) { A.Playing = false; }
	}
	internal static void Play(tWindowState aState)
	{
		mVoxelProcedural.Apply(aState);
		if (aState.Procedural.Draft != null) { return; }
		if (aState.Animation is not { } A || A.Clip.Mode == mVoxelAnimation.tMode.Collection) { return; }
		mVoxelEditorFiles.CancelInteraction(aState);
		A.Playing = !A.Playing;
		A.Started = aState.Clock.Elapsed.TotalSeconds;
		A.StartFrame = A.Index == A.Clip.Frames.Count - 1 ? 0 : A.Index;
	}
	internal static mUIInput.tSnapshot Input(tWindowState aState, mUIInput.tSnapshot aInput, tUIId? aFocus)
	{
		if (aState.Animation is not { ShowTimeline: true } A || aState.Scene != null || aState.File.Dialog != mVoxelEditorFiles.tDialog.None || mVoxelEditorCommands.IsTextField(aFocus)) { return aInput; }
		if (aInput.IsPressed(SDL3.SDL.Keycode.Escape)) { A.Playing = false; }
		
		if (aInput.IsDown(SDL3.SDL.Keycode.LAlt) || aInput.IsDown(SDL3.SDL.Keycode.RAlt))
		{
			if (aInput.IsPressed(SDL3.SDL.Keycode.Left)) { Select(aState, A.Index - 1); }
			if (aInput.IsPressed(SDL3.SDL.Keycode.Right)) { Select(aState, A.Index + 1); }
		}
		
		if ((aInput.IsDown(SDL3.SDL.Keycode.LCtrl) || aInput.IsDown(SDL3.SDL.Keycode.RCtrl)) && aInput.IsPressed(SDL3.SDL.Keycode.Return)) { Play(aState); return aInput with { KeysPressed = aInput.KeysPressed.Remove(SDL3.SDL.Keycode.Return) }; }
		return aInput;
	}
	internal static mVoxelReferences.tReference[] Ghosts(tWindowState aState)
	{
		if (aState.Animation is not { Playing: false, Onion: > 0, ShowTimeline: true } A) { return []; }
		var Stamp = aState.Editor.Revision * 4096 + A.Index * 8L + A.Onion;
		
		if (A.GhostStamp != Stamp)
		{
			A.Ghosts = Enumerable.Range(-A.Onion, A.Onion * 2 + 1).Where(D => D != 0 && A.Index + D >= 0 && A.Index + D < A.Clip.Frames.Count).Select(D => mVoxelReferences.FromVoxels(A.Clip.Frames[A.Index + D].Voxels, A.Index + D, Math.Abs(D) == 1 ? 50 : 25, D < 0 ? V3(80, 220, 110) : V3(235, 85, 85), aState.Editor.Revision)).ToArray();
			A.GhostStamp = Stamp;
		}
		
		return A.Ghosts;
	}
	internal static tBool ApplyField(tWindowState aState, tText aField)
	{
		var A = aState.Animation!;
		
		if (aField == "animation-fps")
		{
			if (!tReal32.TryParse(A.Fps, NumberStyles.Float, CultureInfo.InvariantCulture, out var Fps) || !tReal32.IsFinite(Fps) || Fps <= 0)
			{
				A.Error = "FPS must be finite and positive.";
				return false;
			}
			
			Change(aState, S => S.Clip.FramesPerSecond = Fps);
		}
		else
		{
			if (!tNat8.TryParse(A.Reference, out var Back) || Back > A.Index)
			{
				A.Error = "Reference must be 0 or up to 255 earlier frames.";
				return false;
			}
			
			Change(aState, S => S.Clip.Frames[S.Index].Reference = Back);
		}
		
		A.Error = "";
		return true;
	}

	internal static void DiscardField(tState aAnimation, tText aField)
	{
		if (aField == "animation-fps") { aAnimation.Fps = aAnimation.Clip.FramesPerSecond.ToString(CultureInfo.InvariantCulture); }
		else { aAnimation.Reference = aAnimation.Clip.Frames[aAnimation.Index].Reference.ToString(CultureInfo.InvariantCulture); }
		
		aAnimation.Error = "";
	}

	internal static void Draw(mRef.tRef<tUIPanel> aRoot, tWindowState aState)
	{
		if (aState.Animation is not { ShowTimeline: true } A || aState.Scene != null) { return; }
		var Root = aRoot.RequireOpenPanel();
		var Width = aState.ViewportSize.X;
		
		using var Panel = new mRef.tRef<tUIPanel>(
			Root with {
				Draw = new((mVoxelEditorLayout.Left(aState), Root.Draw.Size.Y - mVoxelChrome.StatusHeight - Height(aState)), (Width, Height(aState)), new("animation-timeline"), [new mUICommands.tFillRect(default, (Width, Height(aState)), new(24, 30, 37))]),
				Input = aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.Input : mUIInput.tSnapshot.Empty,
				AutomationRequests = aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Root.AutomationRequests : [],
				IsRoot = false,
				Size = default
			}
		);
		
		Panel.With<mUIButton.tStyle>(
			S => S with { PaddingX = 6, PaddingY = 4 },
			Padded => Padded.AddListV(
				S => S with { MinSpacing = 3, Padding = tUIPadding.All(4) },
				P =>
				{
					P.AddListWrappedH(
						S => mVoxelTools.Row(S, 4),
						Row =>
						{
							if (mVoxelChrome.Button(Row, aState, "animation-previous", mVoxelIcons.tIcon.PreviousFrame, "Previous frame", "Previous frame | Alt+Left", aWidth: 28, aHeight: 28)) { Select(aState, A.Index - 1); }
							if (mVoxelChrome.Button(Row, aState, "animation-play", A.Playing ? mVoxelIcons.tIcon.Pause : mVoxelIcons.tIcon.Play, A.Playing ? "Pause" : "Play", "Play / pause | Ctrl+Enter | Esc pauses", aEnabled: A.Clip.Mode != mVoxelAnimation.tMode.Collection, aWidth: 28, aHeight: 28)) { Play(aState); }
							if (mVoxelChrome.Button(Row, aState, "animation-next", mVoxelIcons.tIcon.NextFrame, "Next frame", "Next frame | Alt+Right", aWidth: 28, aHeight: 28)) { Select(aState, A.Index + 1); }
							if (mVoxelChrome.Button(Row, aState, "animation-mode", mVoxelIcons.tIcon.Timeline, "Playback mode: " + A.Clip.Mode, "Change playback mode", aCaption: A.Clip.Mode.ToString(), aHeight: 28)) { Change(aState, S => S.Clip.Mode = (mVoxelAnimation.tMode)(((tInt32)S.Clip.Mode + 1) % 4)); }
							Row.AddTextInput(new("animation-fps"), ref A.Fps, "FPS", S => S with { Length = 60 });
							if (mVoxelChrome.Button(Row, aState, "animation-apply-fps", mVoxelIcons.tIcon.Check, "Apply frame rate", "Apply frame rate | Enter", aWidth: 28, aHeight: 28)) { ApplyField(aState, "animation-fps"); }
							if (mVoxelChrome.Button(Row, aState, "animation-onion", mVoxelIcons.tIcon.OnionSkin, $"Onion skin: {A.Onion}", "Cycle the number of neighboring frames shown", A.Onion > 0, aCaption: A.Onion.ToString(), aHeight: 28)) { A.Onion = (A.Onion + 1) % 5; A.GhostStamp = -1; }
						}
					);
				
					P.AddListH(
						S => S with { MinSpacing = 3 },
						Row =>
						{
							if (mVoxelChrome.Button(Row, aState, "animation-insert", mVoxelIcons.tIcon.NewFrame, "Insert blank frame", "Insert blank frame", aWidth: 28, aHeight: 28)) { Insert(aState, false); }
							if (mVoxelChrome.Button(Row, aState, "animation-duplicate", mVoxelIcons.tIcon.Duplicate, "Duplicate frame", "Duplicate frame", aWidth: 28, aHeight: 28)) { Insert(aState, true); }
							if (mVoxelChrome.Button(Row, aState, "animation-delete", mVoxelIcons.tIcon.Delete, "Delete frame", "Delete frame", aWidth: 28, aHeight: 28)) { Delete(aState); }
							var Count = Math.Max(1, (Width - 108) / 38);
							var Start = A.Index / Count * Count;
						
							for (var I = Start; I < Math.Min(A.Clip.Frames.Count, Start + Count); I++)
							{
								var Frame = I;
								if (Row.AddButton(new("animation-frame-" + I), (I == A.Index ? "[" : "") + (I + 1) + (I == A.Index ? "]" : ""), S => S with { MinWidth = 34, PaddingX = 3 })) { Select(aState, Frame); }
							}
						}
					);
				
					P.AddListWrappedH(
						S => mVoxelTools.Row(S, 4),
						Row =>
						{
							Row.AddTextInput(new("animation-reference"), ref A.Reference, "Base frame", S => S with { Length = 96 });
							if (mVoxelChrome.Button(Row, aState, "animation-apply-reference", mVoxelIcons.tIcon.Check, "Apply base frame", "Apply base frame offset | 0 = empty | Enter", aWidth: 28, aHeight: 28)) { ApplyField(aState, "animation-reference"); }
						}
					);

					if (A.Error.Length > 0)
					{
						var Style = P.RequireOpenPanel().GetStyle(() => mUIText.tStyle.Default).Resolve(P.RequireOpenPanel());
						P.AddText(Style.Ellipsize(A.Error, Math.Max(0, Width - 8)), S => S with { Color = new(255, 128, 128) });
					}
				}
			)
		);
		
		var Done = Panel.RequireOpenPanel();
		aRoot.Set(mUI.AddElementDraw(Root with { State = Done.State, AutomationRequests = aState.File.Dialog == mVoxelEditorFiles.tDialog.None ? Done.AutomationRequests : Root.AutomationRequests, FocusOrderCurrent = Done.FocusOrderCurrent }, Done.Draw));
	}
}