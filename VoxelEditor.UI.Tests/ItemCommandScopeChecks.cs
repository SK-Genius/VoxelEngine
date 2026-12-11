using System;
using System.IO;
using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class ItemCommandScopeChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext)
	{
		var Checks = 0;
		var Folder = Path.Combine(Path.GetTempPath(), "VoxelItemCommands-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(Folder);
		
		try
		{
			var Source = mVoxelSprite.Create(16);
			Source[3, 4, 5] = RGB(4, 2, 1);
			CustomColors(Source).Smoothing = true;
			var LeafPath = Path.Combine(Folder, "leaf_Figur[figur].van");
			mVoxelSprite.Save(LeafPath, Source);
			var GroupPath = Path.Combine(Folder, "assembly_Figur[figur].vgrp");
			mVoxelEnvironment.Save(GroupPath, new() { Assets = ["leaf"], Instances = [new()] });
			var ScenePath = Path.Combine(Folder, "Scene.venv");
			mVoxelEnvironment.Save(ScenePath, new() { Assets = ["assembly"], Instances = [new()] });
			var OriginalLeaf = File.ReadAllBytes(LeafPath);
			var OriginalGroup = File.ReadAllBytes(GroupPath);
			var OriginalScene = File.ReadAllBytes(ScenePath);
			
			foreach (var Native in new[] { false, true })
			{
				Console.WriteLine("Voxel item command scope: " + (Native ? "GPU" : "Software"));
				using var State = new tWindowState { ActiveDocument = -1, Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
				State.File.AssetsDirectory = Folder;
				if (Native) { ToggleRenderer(State); }
				void Draw() => mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				void Invoke(tText Id) { aContext.QueueUIAutomationRequest(new(new(Id), mUIAutomationShared.tAction.Invoke, null)); Draw(); Draw(); }
				
				foreach (var PathName in new[] { LeafPath, GroupPath, ScenePath, GroupPath, LeafPath })
				{
					mVoxelEditorFiles.OpenPath(State, PathName);
					State.Editor.MousePos = V2(-1);
					Draw();
					Draw();
					var Voxel = PathName == LeafPath;
					Check(State.File.Error.Length == 0 && mVoxelEditorCommands.IsVoxelItem(State) == Voxel, "Opening an item selected the wrong editor kind.");
					Check(aContext.State.ElementRectsPrev.ContainsKey(new("model-smoothing")) == Voxel && aContext.State.ElementRectsPrev.ContainsKey(new("panel-upscale")) == Voxel, "Smoothing or upscale controls appeared outside a voxel item or remained after switching tabs.");
					Check(Enum.GetValues<tSmoothingMode>().All(Mode => (mVoxelEditorCommands.UpscaleEdge(State, Mode) > 0) == Voxel), "Upscale availability does not match the document type.");
					Check(mVoxelDocuments.TypeLabel(State) == (Voxel ? "VOXEL ITEM (.van)" : PathName == GroupPath ? "GROUP (.vgrp)" : "SCENE (.venv)"), "The editor does not identify the actual file type.");
					if (Voxel) { continue; }
					var Scene = State.Scene!;
					var Before = mVoxelEnvironmentJNI.Format(Scene.Data);
					var Target = State.Editor.TargetBlock;
					var Leaf = Scene.Linked["leaf"].Voxels;
					mVoxelEditorCommands.ToggleSmoothing(State);
					foreach (var Mode in Enum.GetValues<tSmoothingMode>()) { mVoxelEditorCommands.Upscale(State, Mode); }
					Invoke("model-smoothing");
					Invoke("model-scale3-smooth");
					Check(State.Scene == Scene && ReferenceEquals(Target, State.Editor.TargetBlock) && Before == mVoxelEnvironmentJNI.Format(Scene.Data) && State.History.Index == 0 && State.Editor.Revision == 0, "Voxel-only commands modified a group or scene.");
					Check(ReferenceEquals(Leaf, Scene.Linked["leaf"].Voxels) && CustomColors(Leaf).Smoothing, "Rejected group/scene commands changed the referenced voxel item's smoothing.");
				}
				
				var VoxelPath = State.File.Path;
				State.File.Path = GroupPath;
				var Block = State.Editor.TargetBlock;
				mVoxelEditorCommands.ToggleSmoothing(State);
				mVoxelEditorCommands.Upscale(State, tSmoothingMode.Shrink3);
				Check(mVoxelEditorCommands.UpscaleEdge(State, tSmoothingMode.Shrink3) == 0 && ReferenceEquals(Block, State.Editor.TargetBlock) && State.History.Index == 0 && CustomColors(Block).Smoothing, "A group file path allowed voxel-only commands with stale document state.");
				State.File.Path = VoxelPath;
			}
			
			Check(OriginalLeaf.SequenceEqual(File.ReadAllBytes(LeafPath)) && OriginalGroup.SequenceEqual(File.ReadAllBytes(GroupPath)) && OriginalScene.SequenceEqual(File.ReadAllBytes(ScenePath)), "Command availability or rejected commands changed saved assets.");
		}
		finally { Directory.Delete(Folder, true); }
		
		return Checks;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
	}
}