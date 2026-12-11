using System.Runtime.InteropServices;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;
using static mVoxelRenderer;

internal static class
mVoxelColorUI {
	private sealed class
	tUsage {
		internal tInt64 Revision = tInt64.MinValue;
		internal tInt32 Mask;
	}

	private static readonly ConditionalWeakTable<tColor[,,], tUsage>
	cUsage = new();

	internal static void
	Draw(
		mRef.tRef<tUIPanel> aP,
		tWindowState aState
	) {
		var Palette = CustomColors(aState.Editor.TargetBlock);
		var SelectedIndex = aState.Editor.SelectedColor.Value & 127;
		aP.AddText("Voxel color");

		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow => {
				foreach (
					var (Id, Label, ChoiceIndex) in new[]
					{
						("color-palette", "Palette", 0),
						("color-custom-1", "Custom 1", (tInt32)cCustomColor1),
						("color-custom-2", "Custom 2", (tInt32)cCustomColor2),
					}
				) {
					var Active = ChoiceIndex == 0 ? SelectedIndex < cCustomColor1 : SelectedIndex == ChoiceIndex;

					if (
						aRow.AddButton(
							new(Id),
							Label,
							a => a with {
								BackgroundStyle = a.BackgroundStyle with {
									Color = Active ? new(30, 131, 188) : new(35, 50, 63),
								},
							}
						)
					) {
						aState.Editor.SelectedColor = (
							ChoiceIndex == 0
							? ResolveColor(aState.Editor.SelectedColor, Palette)
							: new tColor { Value = (tNat8)ChoiceIndex }.WithTransparency(
								aState.Editor.SelectedColor.IsTransparent()
							)
						);
					}
				}
			}
		);

		var Selected = aState.Editor.SelectedColor;
		var Index = Selected.Value & 127;

		mVoxelColorPicker.Palette(
			aP,
			"color",
			ResolveColor(Selected, Palette),
			a => {
				if (Index >= cCustomColor1) {
					SetDefault(Index == cCustomColor1, a);
				} else {
					aState.Editor.SelectedColor = a.WithTransparency(aState.Editor.SelectedColor.IsTransparent());
				}
			}
		);

		var Transparent = aState.Editor.SelectedColor.IsTransparent();
		
		if (mVoxelChrome.Button(aP, aState, "color-transparent", mVoxelIcons.tIcon.Transparency, "Transparent color", "Toggle transparency of the selected paint color", Transparent, aCaption: "Transparent"))
		{
			aState.Editor.SelectedColor = aState.Editor.SelectedColor.WithTransparency(!Transparent);
		}
		
		var Mask = Usage(aState.Editor.TargetBlock, mVoxelSelection.RenderRevision(aState));
		if (mVoxelSelection.HasSelection(aState)) { Mask |= Usage(aState.Selection.Model!.Selected, mVoxelSelection.RenderRevision(aState)); }
		
		aState.ShowColorDefaults = mVoxelEditorUI.Section(
			aP,
			"materials",
			"Material defaults",
			aState.ShowColorDefaults
		);

		if (aState.ShowColorDefaults)
		{
			for (var Slot = 1; Slot <= 2; Slot += 1)
			{
				if ((Mask & (1 << (Slot - 1))) == 0 && Index != cCustomColor1 + Slot - 1)
				{
					continue;
				}
				
				var First = Slot == 1;
				aP.AddText($"Custom {Slot}: Default");
				
				mVoxelColorPicker.Palette(
					aP,
					$"custom-{Slot}",
					First ? Palette.First : Palette.Second,
					a =>
					SetDefault(First, a)
				);
			}
		}

		void SetDefault(tBool aFirst, tColor aColor)
		{
			var Own = mVoxelHistory.Begin(aState);
			
			if (aFirst)
			{
				Palette.First = aColor;
			}
			else
			{
				Palette.Second = aColor;
			}
			
			if (Own)
			{
				mVoxelHistory.Commit(aState);
			}
		}
	}

	private static tInt32 Usage(tColor[,,] aVoxels, tInt64 aRevision)
	{
		var Usage = cUsage.GetValue(aVoxels, _ => new());

		if (Usage.Revision != aRevision)
		{
			Usage.Mask = 0;
			
			if (aVoxels.Length == 0)
			{
				return 0;
			}

			foreach (var Color in MemoryMarshal.CreateReadOnlySpan(ref aVoxels[0, 0, 0], aVoxels.Length))
			{
				if ((Color.Value & 127) == cCustomColor1)
				{
					Usage.Mask |= 1;
				}
				
				if ((Color.Value & 127) == cCustomColor2)
				{
					Usage.Mask |= 2;
				}
				
				if (Usage.Mask == 3)
				{
					break;
				}
			}

			Usage.Revision = aRevision;
		}

		return Usage.Mask;
	}

	internal static void DrawInstance(mRef.tRef<tUIPanel> aP, tWindowState aState)
	{
		var Scene = aState.Scene!;
		
		if (Scene.Selected < 0 || Scene.Selected >= Scene.Data.Instances.Count)
		{
			return;
		}
		
		var Instance = Scene.Data.Instances[Scene.Selected];
		
		if (Instance.Light != null)
		{
			return;
		}
		
		if (!Scene.Linked.TryGetValue(Scene.Data.Assets[Instance.AssetIndex], out var Linked))
		{
			return;
		}
		
		if (Linked.Group != null) { DrawGroupColors(aP, aState, Linked, Instance); return; }
		
		var Mask = Usage(Linked.Voxels, Linked.Modified);
		
		if (Mask == 0)
		{
			return;
		}
		
		aP.AddText("ITEM COLORS");
		var Palette = mVoxelEnvironment.Colors(Instance, Linked.Voxels);

		for (var Slot = 1; Slot <= 2; Slot += 1)
		{
			if ((Mask & (1 << (Slot - 1))) == 0)
			{
				continue;
			}
			
			var First = Slot == 1;
			var Inherited = (First ? Instance.CustomColor1 : Instance.CustomColor2) == null;
			aP.AddText($"Custom {Slot}" + (Inherited ? ": Asset default" : ": Custom color"));
			
			mVoxelColorPicker.Palette(
				aP,
				$"item-custom-{Slot}",
				First ? Palette.First : Palette.Second,
				a =>
				Set(a.Value)
			);
			
			if (aP.AddButton(new($"item-custom-{Slot}-reset"), "Default", S => S with { BackgroundStyle = S.BackgroundStyle with { Color = Inherited ? new(30, 131, 188) : new(35, 50, 63) } }))
			{
				Set(null);
			}

			void Set(tNat8? aValue)
			{
				var Own = mVoxelHistory.Begin(aState);
				
				if (First)
				{
					Instance.CustomColor1 = aValue;
				}
				else
				{
					Instance.CustomColor2 = aValue;
				}
				
				if (Own)
				{
					mVoxelHistory.Commit(aState);
				}
			}
		}
	}
	private static void DrawGroupColors(mRef.tRef<tUIPanel> aPanel, tWindowState aState, mVoxelSceneEditor.tLinked aLinked, mVoxelEnvironment.tInstance aInstance)
	{
		var Scene = aState.Scene!;
		var Library = Scene.GroupLibrary!;
		var Node = Library.Nodes[aLinked.Asset.Id];
		var Slots = mVoxelGroups.ColorSlots(Library, Node, aInstance);
		if (Slots.Length == 0) { return; }
		aPanel.AddText("PART COLORS (recursive)");
		
		foreach (var Slot in Slots)
		{
			var Id = "item-part-" + Slot.Key.Replace('/', '-');
			var Panel = aPanel.RequireOpenPanel();
			var Style = Panel.GetStyle(() => mUIText.tStyle.Default).Resolve(Panel);
			var PathLabel = Slot.Label[..Slot.Label.LastIndexOf(" > Custom ", System.StringComparison.Ordinal)];
			foreach (var Name in PathLabel.Split(" > ")) { aPanel.AddText(Style.Ellipsize(Name, cAssetDockWidth - 24)); }
			aPanel.AddText($"Custom {Slot.Slot}: " + (Slot.Overridden ? "Custom color" : "Default"));
			
			aPanel.AddListH(
				S => S with { MinSpacing = 6 },
				Row =>
				{
					if (Row.AddButton(new(Id + "-reset"), "Default", S => S with { BackgroundStyle = S.BackgroundStyle with { Color = !Slot.Overridden ? new(30, 131, 188) : new(35, 50, 63) } })) { Set(null); }
					var Color = ToRGB(Slot.Value);
					var Contrast = Color.X * 299 + Color.Y * 587 + Color.Z * 114 > 140000 ? new tUIColor(0, 0, 0) : new tUIColor(255, 255, 255);
					if (Row.AddButton(new(Id + "-choose"), "Color", S => S with { BackgroundStyle = S.BackgroundStyle with { Color = new((tNat8)Color.X, (tNat8)Color.Y, (tNat8)Color.Z) }, TextStyle = P => P.GetStyle(() => mUIText.tStyle.Default) with { Color = Contrast } })) { Scene.ColorKey = Scene.ColorKey == Slot.Key ? "" : Slot.Key; }
				}
			);
			
			if (Scene.ColorKey == Slot.Key) { mVoxelColorPicker.Palette(aPanel, Id, Slot.Value, Color => Set(Color.Value)); }
			
			void Set(tNat8? Value)
			{
				var Own = mVoxelHistory.Begin(aState);
				mVoxelGroups.SetColor(Library, Node, aInstance, Slot.Key, Value);
				Scene.ExpandedStamp = null;
				if (Own) { mVoxelHistory.Commit(aState); }
			}
		}
	}
}