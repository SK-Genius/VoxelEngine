using static mV3;
using static mVoxelRenderer;

internal static class Program
{
	private static int Checks;
	private static int Main()
	{
		Directory.SetCurrentDirectory(AppContext.BaseDirectory);
		var DirectoryName = Path.Combine(Path.GetTempPath(), "Voxel Explorer Prüfung " + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(DirectoryName);
		
		try
		{
			var Voxels = new tColor[8, 8, 8];
			
			for (var X = 1; X < 7; X++)
			for (var Y = 1; Y < 6; Y++)
			for (var Z = 0; Z < 5; Z++) { Voxels[X, Y, Z] = RGB(4, 1, 0); }
			
			var Model = Path.Combine(DirectoryName, "m001_Würfel[prüfung].van");
			mVoxelSprite.Save(Model, Voxels);
			var Image = Preview.Render(Model, 128);
			Check(Image.Length == 128 * 128 && Image.Count(P => P != Preview.Background) > 1500, "model has visible renderer output");
			Check(Image.Take(128).All(P => P == Preview.Background), "fit leaves a border");
			var Plain = Preview.Render(Model, 128, false);
			Check(!Image.SequenceEqual(Plain), "depth outlines are visible");
			Check(Image.Select((P, I) => (P == Preview.Background) == (Plain[I] == Preview.Background)).All(P => P), "outlines preserve the surface silhouette");
			var Large = Preview.Render(Model, 512);
			var SmallBounds = ImageBounds(Image, 128);
			var LargeBounds = ImageBounds(Large, 512);
			var Common = SmallBounds.Width;
			var Rest = LargeBounds.Width;
			while (Rest != 0) { (Common, Rest) = (Rest, Common % Rest); }
			var SmallFactor = SmallBounds.Width / Common;
			var LargeFactor = LargeBounds.Width / Common;
			Check(LargeFactor > SmallFactor && LargeBounds.Height * SmallFactor == SmallBounds.Height * LargeFactor, "pixel zoom keeps native image proportions");
			
			for (var Y = 0; Y < LargeBounds.Height; Y++)
			for (var X = 0; X < LargeBounds.Width; X++)
			{
				if (Large[(LargeBounds.Y + Y) * 512 + LargeBounds.X + X] != Image[(SmallBounds.Y + Y / LargeFactor * SmallFactor) * 128 + SmallBounds.X + X / LargeFactor * SmallFactor])
				{
					throw new InvalidOperationException("pixel zoom changed a finished pixel or its outline");
				}
			}
			
			Check(true, "pixel zoom copies finished colors and outlines exactly");
			var Upright = new tColor[8, 8, 8];
			for (var Z = 0; Z < 8; Z++) { Upright[3, 3, Z] = Z < 4 ? RGB(0, 0, 4) : RGB(4, 0, 0); }
			var UprightPath = Path.Combine(DirectoryName, "upright.van");
			mVoxelSprite.Save(UprightPath, Upright);
			var UprightPixels = Preview.Render(UprightPath, 128);
			var RedY = UprightPixels.Select((P, I) => (P, Y: I / 128)).Where(V => ((V.P >> 16) & 255) > (V.P & 255) * 2).Average(V => V.Y);
			var BlueY = UprightPixels.Select((P, I) => (P, Y: I / 128)).Where(V => (V.P & 255) > ((V.P >> 16) & 255) * 2).Average(V => V.Y);
			Check(RedY < BlueY, "positive Z appears above the base in Explorer");
			Check(Preview.Render(Model, 1).Length == 1, "one-pixel shell request");
			var Empty = Path.Combine(DirectoryName, "m002_Leer.van");
			mVoxelSprite.Save(Empty, new tColor[8, 8, 8]);
			Check(Preview.Render(Empty, 32).All(P => P == Preview.Background), "empty model");
			var Scene = new mVoxelEnvironment.tEnvironment { Assets = ["m001"], Instances = [new() { AssetIndex = 0 }] };
			var ScenePath = Path.Combine(DirectoryName, "Szene.venv");
			mVoxelEnvironment.Save(ScenePath, Scene);
			Check(Preview.Render(ScenePath, 128).SequenceEqual(Image), "single scene object agrees with model preview");
			Scene.Instances.Add(new() { AssetIndex = -1, Position = [0, 0, 20], Light = new() { Brightness = 32, Shadows = mPointLighting.tShadowMode.VoxelSpace } });
			mVoxelEnvironment.Save(ScenePath, Scene);
			Check(Preview.Render(ScenePath, 128).SequenceEqual(Image), "scene lights do not introduce preview shadows");
			Scene.Instances.RemoveAt(1);
			var GroupPath = Path.Combine(DirectoryName, "g001_Gruppe.vgrp");
			mVoxelEnvironment.Save(GroupPath, Scene);
			var Nested = new mVoxelEnvironment.tEnvironment { Assets = ["g001"], Instances = [new() { AssetIndex = 0, Rotation = 1, MirrorX = true, Tilt = 2 }] };
			mVoxelEnvironment.Save(ScenePath, Nested);
			var Transformed = mVoxelEnvironment.Transform(Voxels, mVoxelEnvironment.Orientation(Nested.Instances[0]));
			var Expected = Path.Combine(DirectoryName, "expected.van");
			mVoxelSprite.Save(Expected, Transformed);
			Check(Preview.Render(ScenePath, 128).SequenceEqual(Preview.Render(Expected, 128)), "nested group orientation agrees with transformed model");
			var Clip = mVoxelAnimation.Create(Voxels);
			var Blue = new tColor[8, 8, 8];
			
			for (var X = 1; X < 7; X++)
			for (var Y = 1; Y < 6; Y++)
			for (var Z = 0; Z < 5; Z++) { Blue[X, Y, Z] = RGB(0, 1, 4); }
			
			Clip.Frames.Add(new() { Voxels = Blue });
			Clip.Mode = mVoxelAnimation.tMode.Collection;
			mVoxelAnimation.Save(Model, Clip);
			Check(Preview.Render(Model, 128).SequenceEqual(Image), "animation thumbnail uses first frame");
			Scene.Instances[0].Frame = 1;
			mVoxelEnvironment.Save(ScenePath, Scene);
			mVoxelSprite.Save(Expected, Blue);
			Check(Preview.Render(ScenePath, 128).SequenceEqual(Preview.Render(Expected, 128)), "scene Collection uses saved frame");
			Scene.Instances.Add(new() { AssetIndex = 0, Position = [100000, -100000, 0] });
			mVoxelEnvironment.Save(ScenePath, Scene);
			Check(Preview.Render(ScenePath, 128).Length == 128 * 128, "far apart scene uses bounded output");
			Nested.Instances[0].Yaw = 90;
			mVoxelEnvironment.Save(ScenePath, Nested);
			Check(Preview.Render(ScenePath, 256).Any(P => P != Preview.Background), "group scene yaw renders");
			Scene.Assets[0] = "missing";
			mVoxelEnvironment.Save(ScenePath, Scene);
			Reject(() => Preview.Render(ScenePath, 128), "missing dependency rejected");
			File.WriteAllText(Expected, "broken");
			Reject(() => Preview.Render(Expected, 128), "corrupt VAN rejected");
			Reject(() => Preview.Render(Model, 1025), "oversized output rejected");
			var Output = Path.Combine(DirectoryName, "preview.bmp");
			Preview.WriteBitmap(Output, Image, 128);
			var Bytes = File.ReadAllBytes(Output);
			Check(Bytes[0] == 'B' && Bytes[1] == 'M' && BitConverter.ToInt32(Bytes, 22) == -128 && Bytes.Length == 54 + Image.Length * 4, "valid top-down BMP");
			Console.WriteLine($"Explorer renderer: {Checks} checks passed.");
			return 0;
		}
		catch (Exception Error) { Console.Error.WriteLine(Error); return 1; }
		finally { Directory.Delete(DirectoryName, true); }
	}
	private static void Check(bool aCondition, string aMessage)
	{
		if (!aCondition) { throw new InvalidOperationException(aMessage); }
		Checks++;
	}
	private static (int X, int Y, int Width, int Height) ImageBounds(int[] aPixels, int aSize)
	{
		var Xs = aPixels.Select((P, I) => (P, X: I % aSize, Y: I / aSize)).Where(V => V.P != Preview.Background).ToArray();
		var Left = Xs.Min(V => V.X);
		var Top = Xs.Min(V => V.Y);
		return (Left, Top, Xs.Max(V => V.X) - Left + 1, Xs.Max(V => V.Y) - Top + 1);
	}
	private static void Reject(Action aAction, string aMessage)
	{
		try { aAction(); }
		catch (Exception Error) when (Error is IOException or InvalidDataException or ArgumentException) { Checks++; return; }
		
		throw new InvalidOperationException(aMessage);
	}
}