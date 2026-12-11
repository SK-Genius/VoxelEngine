using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using ImGUI;
using ImGUI.SDL3;
using static mV2;
using static mV3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static partial class mVoxelSceneEditor
{
	internal static void SetLighting(tWindowState aState, mVoxelEnvironment.tSceneLighting aLighting)
	{
		var Data = aState.Scene!.Data;
		if (Data.Lighting == aLighting) { return; }
		var Own = mVoxelHistory.Begin(aState);
		Data.Lighting = aLighting;
		if (Own) { mVoxelHistory.Commit(aState); }
	}

	internal static readonly tLinked LightMarker = new()
	{
		Asset = new("point-light", "Light source", [], "", 1),
		Voxels = new tColor[1, 1, 1]
		{
			{
				{ new() { Value = 125 } },
			},
		},
	};

	internal static tLinked? FullAsset(tSceneState aScene, mVoxelEnvironment.tInstance aInstance)
	{
		if (aInstance.Light != null) { return LightMarker; }
		var Linked = aScene.ExpandedLinks.GetValueOrDefault(aInstance) ?? aScene.Linked.GetValueOrDefault(aScene.Data.Assets[aInstance.AssetIndex]);
		if (Linked?.Animation is not { Mode: mVoxelAnimation.tMode.Collection } Clip) { return Linked; }
		var Frame = Clip.FrameAt(0, aInstance.Frame);
		if (!Linked.FrameVariants.TryGetValue(Frame, out var Variant)) { Variant = new() { Asset = Linked.Asset, Modified = Linked.Modified, Voxels = Clip.Frames[Frame].Voxels }; Linked.FrameVariants.Add(Frame, Variant); }
		return Variant;
	}

	internal static void AddLight(tWindowState aState)
	{
		var Scene = aState.Scene!;
		
		if (!Position(aState, out var Pos))
		{
			return;
		}
		
		var Own = mVoxelHistory.Begin(aState);
		
		Scene.Data.Instances.Add(
			new()
			{
				AssetIndex = -1,
				Position = Pos,
				Light = new(),
			}
		);
		
		Scene.PlaceMode = false;
		Select(aState, Scene.Data.Instances.Count - 1);
		
		if (Own)
		{
			mVoxelHistory.Commit(aState);
		}
	}

	internal static void SelectLight(tSceneState aScene, mVoxelEnvironment.tPointLight aLight)
	{
		aScene.LightBrightness = aLight.Brightness.ToString("0.###", CultureInfo.InvariantCulture);
	}

	internal static void ApplyLight(tWindowState aState)
	{
		var Scene = aState.Scene!;
		
		if (Scene.Selected < 0 || Scene.Data.Instances[Scene.Selected].Light is not { } Light)
		{
			return;
		}
		
		if (
			!tReal32.TryParse(
				Scene.LightBrightness.Replace(',', '.'),
				NumberStyles.Float,
				CultureInfo.InvariantCulture,
				out var B
			)
			|| !tReal32.IsFinite(B)
			|| B is < 0 or > 32
		)
		{
			Scene.Error = "Light: brightness 0-32.";
			return;
		}
		
		var Own = mVoxelHistory.Begin(aState);
		Light.Brightness = B;
		Scene.Error = "";
		
		if (Own)
		{
			mVoxelHistory.Commit(aState);
		}
	}

	private static void DrawLightInspector(mRef.tRef<tUIPanel> aP, tWindowState aState)
	{
		var Scene = aState.Scene!;
		
		if (Scene.Selected < 0 || Scene.Data.Instances[Scene.Selected].Light is not { } Light)
		{
			return;
		}

		mVoxelColorPicker.Draw(
			aP,
			"light-color",
			V3(Light.Color[0], Light.Color[1], Light.Color[2]),
			a =>
			{
				var Own = mVoxelHistory.Begin(aState);
				Light.Color = [a.X, a.Y, a.Z];
				
				if (Own)
				{
					mVoxelHistory.Commit(aState);
				}
			}
		);

		aP.AddTextInput(
			new("light-brightness"),
			ref Scene.LightBrightness,
			"Brightness (radius in m)",
			a =>
			a with
			{
				Length = 276,
				FieldHeight = 25,
			}
		);
		
		aP.AddText($"Influence radius: {Light.Brightness:0.###} m / {Light.Brightness * Scene.Metrics.Meter:0.##} voxels");

		if (mVoxelChrome.Button(aP, aState, "scene-light-apply", mVoxelIcons.tIcon.Check, "Apply light", "Apply light brightness | Enter"))
		{
			ApplyLight(aState);
		}
		
		aP.AddText("Shadows");

		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow =>
			{
				foreach (
					var (Mode, Label) in new[]
					{
						(mPointLighting.tShadowMode.None, "None"),
						(mPointLighting.tShadowMode.ScreenSpace, "Screen"),
						(mPointLighting.tShadowMode.VoxelSpace, "Voxel"),
					}
				)
				{
					if (
						aRow.AddButton(
							new($"light-shadow-{Mode}"),
							Label,
							a =>
							a with
							{
								MinWidth = 88,
								BackgroundStyle = a.BackgroundStyle with
								{
									Color = Light.Shadows == Mode ? new(30, 131, 188) : new(35, 50, 63),
								},
							}
						)
					)
					{
						var Own = mVoxelHistory.Begin(aState);
						Light.Shadows = Mode;
						
						if (Own)
						{
							mVoxelHistory.Commit(aState);
						}
					}
				}
			}
		);
	}

	internal sealed class tPointLightCache
	{
		private readonly record struct tCaster(
			tLinked Asset,
			tColor[,,] Voxels,
			tInt64 Modified,
			tV3 Origin,
			tInt32 Orientation,
			tReal32 Yaw,
			tInt32 Directions,
			tV3 Min,
			tV3 Max
		);

		private sealed class tShadow
		{
			public required tCaster[] Casters;
			public mPointLighting.tVoxelField? Field;
		}

		private Dictionary<(tV3 Position, tReal32 Radius), tShadow> Shadows = new();
		private mPointLighting.tLight[] Lights = [];
		private mPointLighting.tVoxelField Combined = new();
		private tBool Combine;

		public void Update(tSceneState aScene, IReadOnlyList<mVoxelEnvironment.tInstance> aInstances)
		{
			var Meter = aScene.Metrics.Meter;
			var Lights = new List<mPointLighting.tLight>();
			var Casters = new List<tCaster>();
			var Directions = aScene.ViewEnvironment.Matrixes?.GetLength(0) ?? 0;

			for (var I = 0; I < aInstances.Count; I++)
			{
				var Item = aInstances[I];

				if (Item.Light is not { } L) { continue; }
				var P = Item.Position;
				Lights.Add(new(V3(P[0], P[1], P[2]), V3(L.Color[0], L.Color[1], L.Color[2]), L.Brightness, L.Brightness * Meter, L.Shadows, aScene.ExpandedOwners?[I] ?? I));
			}

			this.Lights = Lights.ToArray();
			var Shapes = this.Lights.Where(CastsVoxelShadow).Select(L => (L.Position, L.Radius)).Distinct().ToArray();

			if (Shapes.Length > 0)
			{
				foreach (var Item in aInstances)
				{
					if (Item.Light != null || FullAsset(aScene, Item) is not { } Asset) { continue; }
					var P = V3(Item.Position[0], Item.Position[1], Item.Position[2]);
					var Box = InstanceBounds(aScene, Item, Asset);
					Casters.Add(new(Asset, Asset.Voxels, Asset.Modified, P, mVoxelEnvironment.Orientation(Item), Item.Yaw, Item.Yaw == 0 ? 0 : Directions, P + Box.Min, P + Box.Max));
				}
			}

			var Next = new Dictionary<(tV3 Position, tReal32 Radius), tShadow>();

			foreach (var Shape in Shapes)
			{
				var Nearby = Casters.Where(C => Intersects(C, Shape.Position, Shape.Radius)).ToArray();

				if (this.Shadows.TryGetValue(Shape, out var Previous) && Previous.Casters.AsSpan().SequenceEqual(Nearby))
				{
					Next.Add(Shape, Previous);
				}
				else
				{
					Next.Add(Shape, new() { Casters = Nearby });
				}
			}

			this.Combine |= this.Shadows.Any(Pair => Pair.Value.Field is { Count: > 0 } && !ReferenceEquals(Pair.Value, Next.GetValueOrDefault(Pair.Key)));
			this.Shadows = Next;
		}

		public void Apply(tSceneState aScene, mPointLighting.tFrame aFrame, tV2 aSize)
		{
			var Camera = aScene.ViewEnvironment.Camera;
			var Visible = this.Lights.Where(L => IntersectsViewport(Camera, aSize, L.Position - aScene.Center, L.Radius)).ToArray();
			var VisibleShadows = Visible.Where(CastsVoxelShadow).ToArray();
			var Pending = new List<(tShadow Shadow, tV3 Position, tReal32 Radius)>();

			foreach (var (Shape, Shadow) in this.Shadows)
			{
				if (Shadow.Field != null) { continue; }

				// The renderer traces all point-light rays through one union of shadow voxels.
				// Include an offscreen light when its voxel field can touch a visible light's rays.
				if (!VisibleShadows.Any(L => Within(Shape.Position - L.Position, Shape.Radius + L.Radius + 4))) { continue; }
				Pending.Add((Shadow, Shape.Position, Shape.Radius));
			}

			if (Pending.Count > 0) { this.Build(aScene, Pending); }

			if (this.Combine)
			{
				var Field = new mPointLighting.tVoxelField();

				foreach (var Shadow in this.Shadows.Values)
				{
					if (Shadow.Field is { } Part) { Field.UnionWith(Part); }
				}

				if (!this.Combined.SameOccupancy(Field)) { this.Combined = Field; }
				this.Combine = false;
			}

			aFrame.Lights = Visible;
			aFrame.Voxels = this.Combined;
			aFrame.Center = aScene.Center;
		}

		private static tBool CastsVoxelShadow(mPointLighting.tLight aLight) =>
		aLight.Shadows == mPointLighting.tShadowMode.VoxelSpace && aLight.Radius > 0;

		private static tBool Within(tV3 aDelta, tReal32 aRadius) =>
		mPointLighting.Vector(aDelta).LengthSquared() <= aRadius * aRadius;

		private static tBool Intersects(tCaster aCaster, tV3 aPosition, tReal32 aRadius)
		{
			var Nearest = mV3.Max(aCaster.Min, mV3.Min(aPosition, aCaster.Max));
			return Within(Nearest - aPosition, aRadius);
		}

		private static tBool IntersectsViewport(tCamera aCamera, tV2 aSize, tV3 aPosition, tReal32 aRadius)
		{
			var Origin = aCamera.SampleOffset(aSize) >> 1;
			var Last = aCamera.SampleOffset(aSize - V2(1));

			tBool Axis(tV3 aAxis, tInt32 aOffset, tInt32 aLast)
			{
				var A = mPointLighting.Vector(aAxis);
				var Center = Vector3.Dot(mPointLighting.Vector(aPosition), A) + aOffset;
				// Inverse projection and correction from voxel position bits can move a sample by up to three voxels per axis.
				var Extent = Math.Max(0, aRadius) * A.Length() + 3 * mV3.Sum(aAxis.Abs());
				return Center + Extent >= 0 && Center - Extent <= aLast;
			}

			return Axis(aCamera.M.X, Origin.X, Last.X) && Axis(aCamera.M.Y, Origin.Y, Last.Y);
		}

		private void Build(tSceneState aScene, List<(tShadow Shadow, tV3 Position, tReal32 Radius)> aPending)
		{
			var Casters = new Dictionary<tCaster, List<(tV3 Position, tReal32 RadiusSquared, mPointLighting.tVoxelField Field)>>();
			var Fields = new List<(tShadow Shadow, mPointLighting.tVoxelField Field)>();

			foreach (var (Shadow, Position, Radius) in aPending)
			{
				var Field = new mPointLighting.tVoxelField();
				Fields.Add((Shadow, Field));

				foreach (var Caster in Shadow.Casters)
				{
					if (!Casters.TryGetValue(Caster, out var Lights))
					{
						Lights = new();
						Casters.Add(Caster, Lights);
					}

					Lights.Add((Position, (Radius + 1) * (Radius + 1), Field));
				}
			}

			foreach (var (Caster, Lights) in Casters)
			{
				var Voxels = Caster.Voxels;
				var Size = V3(Voxels.GetLength(0));
				var Raw = AssetBounds(Caster.Asset, 0);
				var View = Caster.Directions == 0 ? null : ObjectView(aScene.ViewEnvironment, Caster.Yaw);
				var Center = View == null ? V3() : RenderCenter(Caster.Asset, Caster.Orientation);

				for (var X = Raw.Min.X; X < Raw.Max.X; X++)
				{
					for (var Y = Raw.Min.Y; Y < Raw.Max.Y; Y++)
					{
						for (var Z = Raw.Min.Z; Z < Raw.Max.Z; Z++)
						{
							var C = Voxels[X, Y, Z];

							if (C.IsEmpty() || C.IsTransparent()) { continue; }
							var P = mVoxelOrientation.Point(V3(X, Y, Z), Caster.Orientation, Size);

							if (View is { } V) { P = Center + V.ToWorld(P - Center); }
							P += Caster.Origin;

							foreach (var (Position, RadiusSquared, Field) in Lights)
							{
								if (mPointLighting.Vector(P - Position).LengthSquared() <= RadiusSquared) { Field.Add(P); }
							}
						}
					}
				}
			}

			foreach (var (Shadow, Field) in Fields)
			{
				Shadow.Field = Field;
				this.Combine |= Field.Count != 0;
			}
		}
	}

	internal static mPointLighting.tFrame CreateLighting(tSceneState aScene, tV2 aSize)
	{
		var Cache = new tPointLightCache();
		Cache.Update(aScene, RenderInstances(aScene));
		var Frame = new mPointLighting.tFrame { Lights = [], Voxels = new() };
		Cache.Apply(aScene, Frame, aSize);
		return Frame;
	}

	internal static void PrepareLights(tWindowState aState, tV2 aSize)
	{
		var Scene = aState.Scene;
		
		if (Scene == null)
		{
			aState.Editor.RenderEnv.PointLighting = null;
			return;
		}

		Scene.ViewEnvironment = aState.Editor.RenderEnv;
		var Enabled = aState.Settings.Scene.PointLights;
		var Instances = Enabled ? RenderInstances(Scene) : [];
		var ShowMap = aState.Editor.DebugRenderMode == tDebugRenderMode.Lightmap;

		if (!Enabled || !ShowMap && Instances.All(I => I.Light == null))
		{
			Scene.LightCache = null;
			Scene.Lighting = null;
			aState.Editor.RenderEnv.PointLighting = null;
			return;
		}

		var Hash = new HashCode();
		// Object yaw is quantized by the pattern's direction count. The shadow field is in world space.
		Hash.Add(Scene.ViewEnvironment.Matrixes?.GetLength(0) ?? 0);
		Hash.Add(aState.Editor.Revision);
		Hash.Add(Scene.Metrics.Meter);
		
		foreach (var (Id, L) in Scene.Linked)
		{
			Hash.Add(Id);
			Hash.Add(L.Modified);
			Hash.Add(L.Voxels);
			Hash.Add(L);
		}
		
		foreach (var Id in Scene.Data.Assets) { Hash.Add(Id); }

		foreach (var I in Instances)
		{
			Hash.Add(I.AssetIndex);
			Hash.Add(I.Position[0]);
			Hash.Add(I.Position[1]);
			Hash.Add(I.Position[2]);
			Hash.Add(I.Rotation);
			Hash.Add(I.Frame);
			Hash.Add(I.Tilt);
			Hash.Add(I.Yaw);
			Hash.Add(I.MirrorX);
			Hash.Add(I.MirrorY);
			
			if (I.Light is { } L)
			{
				Hash.Add(L.Brightness);
				Hash.Add(L.Shadows);
				
				foreach (var C in L.Color)
				{
					Hash.Add(C);
				}
			}
		}
		
		if (Scene.ExpandedOwners is { } Owners)
		{
			foreach (var Owner in Owners) { Hash.Add(Owner); }
		}

		var Stamp = Hash.ToHashCode();
		
		if (Scene.Lighting == null || Scene.LightingStamp != Stamp)
		{
			Scene.LightCache ??= new();
			Scene.LightCache.Update(Scene, Instances);
			Scene.Lighting ??= new() { Lights = [], Voxels = new() };
			Scene.LightingStamp = Stamp;
		}
		
		Scene.LightCache!.Apply(Scene, Scene.Lighting, aSize);
		Scene.Lighting.ShowMap = ShowMap;
		aState.Editor.RenderEnv.PointLighting = Scene.Lighting;
	}

	private static void GroundLights(tWindowState aState)
	{
		var Lighting = aState.Editor.RenderEnv.PointLighting!;
		var Scene = aState.Scene!;
		var Size = aState.Editor.Canvas.Size;
		var Env = aState.Editor.RenderEnv;
		var Canvas = aState.Editor.Canvas;
		var Shadow = aState.Editor.Shadow;
		var Normal = V3(0, 0, 127);
		var Sun = Math.Max(0, -127 * Env.LightDirection.Z) / 9;

		void Row(tInt32 Y)
		{
			for (var X = 0; X < Size.X; X++)
			{
				if (!Canvas.Color[X, Y].IsEmpty() || !LocalPlane(aState, V2(X, Y), -Scene.Center.Z, out var Local))
				{
					continue;
				}
				
				var Coverage =
				Shadow.Mode == tShadowMode.Soft
				? SurfaceShadowOcclusion(Shadow, Env.LightDirection, Local, V3(0, 0, 1), -1)
				: ShadowDistance(Shadow, Env.LightDirection, Local) < -1 ? 9
				: 0;
				
				var Irradiance = Env.LightColors.ScaledIrradiance(Sun * (9 - Coverage) / 9);
				
				var Value =
				mPointLighting.Vector(Irradiance) / tLightColors.cIrradianceScale
				+ Lighting.Irradiance(Env.Camera, Canvas, Local + Scene.Center, Normal);
				
				Lighting.Map[Y * Size.X + X] = Value;
				aState.Pixels[Y * Size.X + X] = unchecked((tInt32)mPointLighting.Color(V3(255), Value));
			}
		}

		if (Env.ParallelSoftware)
		{
			Parallel.For(0, Size.Y, Row);
		}
		else
		{
			for (var Y = 0; Y < Size.Y; Y++)
			{
				Row(Y);
			}
		}
	}
}