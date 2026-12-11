using System;
using System.Collections.Generic;
using System.Linq;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class mVoxelHistory
{
	internal sealed record tSnapshot(
		mVoxelOctree.tTree? Voxels,
		mVoxelEnvironment.tEnvironment? Scene,
		tInt32 Selected,
		tInt64 Revision,
		tInt32[] Selection,
		mVoxelEditing.tSnapshot? VoxelSelection = null,
		mVoxelAnimationEditor.tSnapshot? Animation = null,
		mVoxelMeshImport.tSession? MeshImport = null
	)
	{
		internal IEnumerable<mVoxelOctree.tTree> Trees => (VoxelSelection is { } V ? new[] { V.Original, V.Selected } : Array.Empty<mVoxelOctree.tTree>()).Concat(Animation?.Frames ?? []);
		internal tInt64 Bytes =>
		Voxels != null
		? 0
		: Scene!.Instances.Count * 64L + Scene.Assets.Sum(a => a.Length * 2L) + Scene.Instances.Sum(I => I.PartColors?.Sum(C => C.Key.Length * 2L + 16) ?? 0);
	}

	internal sealed record tChange(tSnapshot Before, tSnapshot After);

	internal sealed class tHistory
	{
		internal readonly List<tChange> Changes = new();
		internal tInt32 Index;
		internal tInt64 NextRevision;
		internal tSnapshot? Pending;
		internal tSnapshot? Current;
		internal tInt64 Bytes => mVoxelOctree.tTree.SharedBytes(Changes.SelectMany(C => new[] { C.Before, C.After }).Append(Pending).Append(Current).Where(S => S != null).SelectMany(S => S!.Trees)) + Changes.Sum(C => C.Before.Bytes + C.After.Bytes);
		internal tBool CanUndo => Index > 0 || Pending != null;
		internal tBool CanRedo => Index < Changes.Count;
	}

	private static mVoxelEnvironment.tEnvironment Copy(mVoxelEnvironment.tEnvironment aScene) =>
	new()
	{
		Assets = new(aScene.Assets),
		Instances = aScene.Instances.Select(a => a.Copy()).ToList(),
		FloorHeights = aScene.FloorHeights == null ? null : (tInt32[])aScene.FloorHeights.Clone(),
		VoxelsPerMeter = aScene.VoxelsPerMeter,
		GridStep = aScene.GridStep,
		RoomHeight = aScene.RoomHeight,
		StoreyHeight = aScene.StoreyHeight,
		Lighting = aScene.Lighting,
	};

	private static tSnapshot Capture(tWindowState aState, tSnapshot? aPrevious = null)
	{
		var Animation = mVoxelAnimationEditor.Capture(aState, aPrevious?.Animation);
		var VoxelSelection = aState.Scene == null ? mVoxelSelection.Model(aState).Capture(aPrevious?.VoxelSelection) : null;
		
		return new(
			VoxelSelection?.Original,
			aState.Scene == null ? null : Copy(aState.Scene.Data),
			aState.Scene?.Selected ?? -1,
			aState.Editor.Revision,
			aState.Scene == null ? [] : mVoxelSceneEditor.SelectedIndices(aState.Scene),
			VoxelSelection,
			Animation,
			aState.MeshImport?.Copy()
		);
	}

	private static tBool Equal(tSnapshot aBefore, tSnapshot aAfter)
	{
		if (!mVoxelAnimationEditor.Same(aBefore.Animation, aAfter.Animation)) { return false; }
		
		if (aBefore.VoxelSelection is { } BeforeSelection)
		{
			return aAfter.VoxelSelection is { } AfterSelection && BeforeSelection.Original.Same(AfterSelection.Original) && BeforeSelection.Selected.Same(AfterSelection.Selected);
		}
		
		var Before = aBefore.Scene!;
		var After = aAfter.Scene!;
		
		return Before.Assets.SequenceEqual(After.Assets)
		&& Before.Lighting == After.Lighting
		&& Before.Instances.Count == After.Instances.Count
		&& Before
		.Instances.Zip(After.Instances)
		.All(
			a =>
			a.First.AssetIndex == a.Second.AssetIndex
			&& a.First.Rotation == a.Second.Rotation
			&& a.First.Frame == a.Second.Frame
			&& a.First.Tilt == a.Second.Tilt
			&& a.First.Yaw == a.Second.Yaw
			&& a.First.MirrorX == a.Second.MirrorX
			&& a.First.MirrorY == a.Second.MirrorY
			&& a.First.CustomColor1 == a.Second.CustomColor1
			&& a.First.CustomColor2 == a.Second.CustomColor2
			&& mVoxelGroups.SamePartColors(a.First, a.Second)
			&& a.First.Position.SequenceEqual(a.Second.Position)
			&& (a.First.Light == null ? a.Second.Light == null : a.First.Light.Same(a.Second.Light))
		);
	}

	// A scene drag holds its transaction across frames. Other actions own one
	// transaction each; failed and unchanged actions leave the redo branch intact.
	internal static tBool Begin(tWindowState aState)
	{
		if (aState.Animation is { } Animation) { Animation.Playing = false; }
		
		if (aState.History.Pending != null)
		{
			return false;
		}
		
		aState.History.Pending = Capture(aState, aState.History.Current);
		return true;
	}

	internal static void Commit(tWindowState aState)
	{
		var History = aState.History;
		var Before = History.Pending;
		
		if (Before == null)
		{
			return;
		}
		
		History.Pending = null;
		var After = Capture(aState, Before);
		History.Current = After;
		
		if (Equal(Before, After))
		{
			aState.Editor.Revision = Before.Revision;
			History.Current = After with { Revision = Before.Revision };
			return;
		}
		
		// IDs remain unique after Undo followed by a new edit, including when the
		// abandoned redo branch contains the last saved document state.
		History.NextRevision = Math.Max(History.NextRevision, Math.Max(Before.Revision, aState.File.SavedRevision)) + 1;
		aState.Editor.Revision = History.NextRevision;
		History.Changes.RemoveRange(History.Index, History.Changes.Count - History.Index);
		History.Current = After with { Revision = aState.Editor.Revision };
		History.Changes.Add(new(Before, History.Current));
		History.Index = History.Changes.Count;
		
		while (History.Changes.Count > 1 && (History.Changes.Count > 128 || History.Bytes > 64L * 1024 * 1024))
		{
			History.Changes.RemoveAt(0);
			History.Index -= 1;
		}
	}

	internal static void Discard(tWindowState aState) => aState.History.Pending = null;

	internal static void Step(tWindowState aState, tBool aRedo = false)
	{
		if (aState.Procedural.Draft != null) { mVoxelPointer.Cancel(aState); mVoxelProcedural.Cancel(aState); return; }
		mVoxelEditorFiles.CancelInteraction(aState, false);
		var History = aState.History;
		
		if (aRedo ? !History.CanRedo : !History.CanUndo)
		{
			return;
		}
		
		var Snapshot = aRedo ? History.Changes[History.Index++].After : History.Changes[--History.Index].Before;
		mVoxelAnimationEditor.Restore(aState, Snapshot.Animation);
		aState.MeshImport = Snapshot.MeshImport?.Copy();

		if (Snapshot.VoxelSelection is { } Selection)
		{
			aState.Selection.Model = new(Selection);
			aState.Editor.TargetBlock = aState.Selection.Model.Original;
			
			aState.Selection.Masks.Clear();
			aState.Editor.RenderEnv.SpriteBuffer.Clear();
			aState.Editor.RenderEnv.SpriteClips.Clear();
			aState.Editor.RenderEnv.ShadowBuffer.Clear();
		}
		else
		{
			var Scene = aState.Scene!;
			Scene.Data = Copy(Snapshot.Scene!);
			
			if (Scene.Data.Lighting is { } Lighting)
			{
				RestoreLightDirection(aState, Lighting.Direction);
				Scene.LightPicker.Field = mVoxelLightingUI.tField.None;
			}
			
			Scene.Selected = -1;
			Scene.PlaceMode = false;
			mVoxelSceneEditor.Reload(aState);
			mVoxelSceneEditor.Select(aState, Snapshot.Selected);
			
			foreach (var I in Snapshot.Selection)
			{
				Scene.Selection.Add(I);
			}
		}

		aState.Editor.Revision = Snapshot.Revision;
		History.Current = Snapshot;
		mVoxelDocuments.Capture(aState);
	}
}