using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ImGUI.SDL3;
using static mV2;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class CharacterGroupChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText aRoot)
	{
		var Root = Path.GetFullPath(aRoot);
		using var Manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "Pipoya_Baukasten_Set.json")));
		var Ids = Manifest.RootElement.GetProperty("figures").EnumerateArray().Select(a => a.GetString()!).ToArray();
		var PartIds = Manifest.RootElement.GetProperty("assets").EnumerateArray().Where(a => a.GetProperty("edge").GetInt32() > 0).Select(a => a.GetProperty("id").GetString()!).ToArray();
		var Examples = Manifest.RootElement.GetProperty("exampleScenes").EnumerateArray().Select(a => a.GetString()!).ToArray();
		var Index = mVoxelAssets.Index(Root);
		var Library = new mVoxelGroups.tLibrary(Index);
		var Checks = 0;
		void Check(tBool Value, tText Message) { if (!Value) { throw new Exception(Message); } Checks++; }
		var Expected = new Dictionary<tText, (tNat8[] Colors, tInt16[] Depths, tInt16[] Shadow)>();
		var Output = Path.Combine(Root, "Vorschau");
		Directory.CreateDirectory(Output);
		Check(Ids.Length == 24 && Ids.All(a => Index[a].IsGroup), "The requested figures must be stable-ID groups.");
		
		foreach (var Id in Ids)
		{
			var Group = mVoxelEnvironment.Load(Index[Id].Path);
			Check(Group.Instances.Count == 3 && Group.Assets.All(a => Index[a].IsGroup), "Head, torso and legs must be separate groups: " + Id);
			Check(Library.Expand(Group).Length >= 7, "Character parts were not independently resolved: " + Id);
		}
		
		foreach (var Native in new[] { false, true })
		{
			Console.WriteLine("Modular character SDL: " + (Native ? "GPU" : "Software") + " " + Root);
			using var State = new tWindowState { Editor = mVoxelEditor.Create(V2(720, 640), 1), UIRenderer = aContext.Renderer, ShowAssets = false };
			State.File.AssetsDirectory = Root;
			if (Native) { InitializeRenderer(State, []); }
			State.Thumbnails.UseGpu(Native);
			
			void Draw()
			{
				State.Scene!.LastScan = State.Clock.ElapsedMilliseconds;
				mVoxelEditorUI.Draw(State, aContext, mUIInput.tSnapshot.Empty);
				NativeCapture.Read(State);
			}
			
			void Open(mVoxelEnvironment.tEnvironment Data, tText? PathName = null)
			{
				mVoxelDocuments.Add(State, mVoxelSprite.Create(1), PathName, new() { Data = Data });
				Draw();
				Check(State.Scene!.SourceError.Length == 0, "Character dependency error: " + State.Scene.SourceError);
				Check(!Native || State.Editor.RenderEnv.Renderer is mGpuResidentRenderer.tRenderer && State.RendererError.Length == 0, "Character GPU fallback: " + State.RendererError);
			}
			
			foreach (var Name in Examples)
			{
				Open(mVoxelEnvironment.Load(Path.Combine(Root, Name)), Path.Combine(Root, Name));
				var Colors = State.Editor.Canvas.Color.Cast<tColor>().Select(a => a.Value).ToArray();
				var Depths = State.Editor.Canvas.Deep.Cast<tInt16>().ToArray();
				var Shadow = State.Editor.Shadow.Deep.Cast<tInt16>().ToArray();
				Check(Colors.Count(a => a != 0) > 100, "Modular scene is invisible.");
				
				if (Native)
				{
					var Software = Expected[Name];
					Check(Software.Colors.SequenceEqual(Colors), "Software/GPU modular materials differ: " + Name);
					Check(Software.Depths.SequenceEqual(Depths), "Software/GPU modular depths differ: " + Name);
					Check(Software.Shadow.SequenceEqual(Shadow), "Software/GPU modular shadows differ: " + Name);
				}
				else { Expected[Name] = (Colors, Depths, Shadow); }
				
				SaveBitmap(Path.Combine(Output, Path.GetFileNameWithoutExtension(Name) + (Native ? "-gpu.bmp" : "-software.bmp")), State.Pixels, State.Editor.Canvas.Size.X, State.Editor.Canvas.Size.Y, true);
			}
			
			foreach (var Id in Ids.Concat(PartIds))
			{
				var Image = State.Thumbnails.GetFileForValidation(aContext.Renderer, Index[Id].Path);
				Check(!Image.Empty && Image.Error == null, "Character group thumbnail failed: " + Id + " " + Image.Error);
				var Pixels = Image.ReadPixelsForValidation();
				Check(Pixels.Any(a => a != mVoxelThumbnails.cBackground), "Character thumbnail is blank.");
				SaveBitmap(Path.Combine(Output, Id + (Native ? "-gpu.bmp" : "-software.bmp")), Pixels, mVoxelThumbnails.cSize, mVoxelThumbnails.cSize, false);
			}
			
			// Exercise actual nested picking and transforms on the overlapping hat.
			Open(new() { Assets = ["m366"], Instances = [new() { Rotation = 1, MirrorX = true }] });
			var Occupied = Enumerable.Range(0, State.Pixels.Length).Where(a => !State.Editor.Canvas.Color[a % State.Editor.Canvas.Size.X, a / State.Editor.Canvas.Size.X].IsEmpty()).ToArray();
			Check(Occupied.Length > 100 && Occupied.Where((_, i) => i % 19 == 0).All(a => mVoxelSceneEditor.Pick(State, V2(a % State.Editor.Canvas.Size.X, a / State.Editor.Canvas.Size.X)) == 0), "Nested character picking lost its owner.");
			
			if (Native)
			{
				// This separate state deliberately performs no validation readbacks.
				using var Production = new tWindowState { Editor = mVoxelEditor.Create(V2(360, 320), 1, false), UIRenderer = aContext.Renderer, ShowAssets = false };
				Production.File.AssetsDirectory = Root;
				mVoxelDocuments.Add(Production, mVoxelSprite.Create(1), null, new() { Data = new() { Assets = ["m366"], Instances = [new()] } });
				InitializeRenderer(Production, []);
				for (var I = 0; I < 3; I++) { mVoxelEditorUI.Draw(Production, aContext, mUIInput.tSnapshot.Empty); }
				var Gpu = (mGpuResidentRenderer.tRenderer)Production.Editor.RenderEnv.Renderer!;
				Check(Gpu.Statistics.ValidationReadBytes == 0 && Gpu.Statistics.MetadataReadBytes == 0 && Gpu.BufferReadBytes == Gpu.Statistics.PickReadBytes && Gpu.BufferCopyBytes == 0 && Production.Pixels.Length == 0 && Production.Scene!.Linked.Values.All(a => a.Blocks.Count == 0 && a.RenderBlocks.Count == 0), "Modular production path violated GPU transfer rules.");
			}
		}
		
		return Checks;
	}

	private static void SaveBitmap(tText aPath, tInt32[] aPixels, tInt32 aWidth, tInt32 aHeight, tBool aBottomUp)
	{
		using var Writer = new BinaryWriter(File.Create(aPath));
		Writer.Write((tNat16)0x4d42);
		Writer.Write(54 + aWidth * aHeight * 4);
		Writer.Write(0);
		Writer.Write(54);
		Writer.Write(40);
		Writer.Write(aWidth);
		Writer.Write(aHeight);
		Writer.Write((tNat16)1);
		Writer.Write((tNat16)32);
		Writer.Write(0);
		Writer.Write(aWidth * aHeight * 4);
		Writer.Write(2835);
		Writer.Write(2835);
		Writer.Write(0);
		Writer.Write(0);
		
		for (var Y = 0; Y < aHeight; Y++)
		{
			var SourceY = aBottomUp ? Y : aHeight - 1 - Y;
			for (var X = 0; X < aWidth; X++) { Writer.Write(aPixels[X + SourceY * aWidth]); }
		}
	}
}