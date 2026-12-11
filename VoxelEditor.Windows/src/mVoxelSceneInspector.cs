using System.Linq;
using ImGUI;
using ImGUI.SDL3;
using static mVoxelEditorWin;

internal static partial class mVoxelSceneEditor
{
	internal static void DrawInspector(mRef.tRef<tUIPanel> aP, tWindowState aState)
	{
		var Scene = aState.Scene!;
		var Selected = !Scene.PlaceMode && Scene.Selected >= 0 && Scene.Selected < Scene.Data.Instances.Count;
		
		if (Selected && SelectedIndices(Scene).Length > 1)
		{
			aP.AddText($"{SelectedIndices(Scene).Length} objects selected");
		}
		
		var IsLight = Selected && Scene.Data.Instances[Scene.Selected].Light != null;
		
		aP.AddText(
			IsLight ? "LIGHT SOURCE"
			: Selected ? "SELECTED OBJECT"
			: "PLACEMENT",
			a => a with { Color = new(160, 190, 211) }
		);

		if (!IsLight && Scene.Linked.TryGetValue(Scene.AssetId, out var Linked))
		{
			aP.AddText(Linked.Asset.Name.Length > 32 ? Linked.Asset.Name[..29] + "..." : Linked.Asset.Name);
		}
		else if (!IsLight)
		{
			aP.AddText("No asset selected yet.");
		}
		
		if (Selected && !IsLight && mVoxelMissingAssets.Missing(Scene, Scene.Data.Instances[Scene.Selected]) && mVoxelChrome.Button(aP, aState, "scene-repair-missing", mVoxelIcons.tIcon.Search, "Find replacement", "Replace or remove the missing object", aCaption: "Find replacement")) { mVoxelMissingAssets.Begin(aState, Scene.Selected); }

		DrawRotation(aP, aState);
		
		if (Selected && Scene.Linked.TryGetValue(Scene.AssetId, out var AnimationAsset) && AnimationAsset.Animation is { Mode: mVoxelAnimation.tMode.Collection } Collection)
		{
			var Item = Scene.Data.Instances[Scene.Selected];
			
			aP.AddListH(
				S => S with { MinSpacing = 4 },
				Row =>
				{
					Row.AddText($"Frame {Item.Frame + 1}/{Collection.Frames.Count}");
					
					foreach (var Delta in new[] { -1, 1 })
					{
						if (mVoxelChrome.Button(Row, aState, Delta < 0 ? "scene-frame-previous" : "scene-frame-next", Delta < 0 ? mVoxelIcons.tIcon.PreviousFrame : mVoxelIcons.tIcon.NextFrame, Delta < 0 ? "Previous frame" : "Next frame", "Change the frame of the selected object", aWidth: 28, aHeight: 28)) { mVoxelHistory.Begin(aState); Item.Frame = System.Math.Clamp(Item.Frame + Delta, 0, Collection.Frames.Count - 1); Scene.KnownBounds.Clear(); Scene.ExpandedStamp = null; Scene.LightingStamp = 0; mVoxelHistory.Commit(aState); }
					}
				}
			);
		}

		aP.AddText("POSITION / ORIENTATION", a => a with { Color = new(160, 190, 211) });

		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow =>
			{
				aRow.AddTextInput(new("scene-x"), ref Scene.X, "X", a => a with { Length = 87, FieldHeight = 25 });
				aRow.AddTextInput(new("scene-y"), ref Scene.Y, "Y", a => a with { Length = 87, FieldHeight = 25 });
				aRow.AddTextInput(new("scene-z"), ref Scene.Z, "Z", a => a with { Length = 87, FieldHeight = 25 });
			}
		);

		if (!IsLight)
		{
			for (var Axis = 0; Axis < 3; Axis++)
			{
				var A = Axis;
				var Name = new[] { "X", "Y", "Z" }[A];
				
				aP.AddListH(
					a => a with { MinSpacing = 4 },
					Row =>
					{
						Row.AddText(Name);
						
						foreach (var Turns in new[] { -1, 1 })
						{
							var Id = A == 2 ? Turns > 0 ? "scene-rotate" : "scene-rotate-left" : "scene-rotate-" + Name.ToLowerInvariant() + (Turns < 0 ? "-left" : "");
							var Shortcut = A == 2 ? Turns > 0 ? " | Ctrl+Right" : " | Ctrl+Left" : "";
							if (mVoxelChrome.Button(Row, aState, Id, Turns < 0 ? mVoxelIcons.tIcon.RotateLeft : mVoxelIcons.tIcon.RotateRight, $"Rotate {Name} {Turns * 90} degrees", $"Rotate around {Name} by {Turns * 90} degrees" + Shortcut, aCaption: Turns > 0 ? "+90" : "-90")) { TurnAxis(aState, A, Turns); }
						}
						
						var MirrorShortcut = A == 0 ? " | M" : A == 1 ? " | Shift+M" : "";
						if (mVoxelChrome.Button(Row, aState, "scene-mirror-" + Name.ToLowerInvariant(), mVoxelIcons.tIcon.Mirror, "Mirror " + Name, "Mirror across " + Name + MirrorShortcut)) { MirrorAxis(aState, A); }
					}
				);
			}
		}

		if (Selected)
		{
			aP.AddText("GROUP", a => a with { Color = new(160, 190, 211) });
			
			aP.AddListH(
				a => a with { MinSpacing = 4 },
				aRow =>
				{
					if (mVoxelChrome.Button(aRow, aState, "scene-group", mVoxelIcons.tIcon.Group, "Group", "Group selection | Ctrl+G")) { BeginGroup(aState); }
					
					if (
						SelectedIndices(Scene).Any(i => FullAsset(Scene, Scene.Data.Instances[i])?.Group != null)
						&& mVoxelChrome.Button(aRow, aState, "scene-ungroup", mVoxelIcons.tIcon.Ungroup, "Ungroup", "Ungroup selection | Ctrl+Shift+G")
					) { Ungroup(aState); }
				}
			);

		}

		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow =>
			{
				if (mVoxelChrome.Button(aRow, aState, "scene-apply", mVoxelIcons.tIcon.Check, "Apply", "Apply position / orientation | Enter", aCaption: "Apply"))
				{
					Place(aState, true);
				}
			}
		);

		if (IsLight)
		{
			DrawLightInspector(aP, aState);
		}
		else if (!Scene.PlaceMode)
		{
			mVoxelColorUI.DrawInstance(aP, aState);
		}

		aP.AddText("SELECTION / CLIPBOARD", a => a with { Color = new(160, 190, 211) });

		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow =>
			{
				if (Selected && mVoxelChrome.Button(aRow, aState, "scene-copy", mVoxelIcons.tIcon.Copy, "Copy", "Copy selected objects | Ctrl+C")) { CopySelection(aState); }
				if (aState.SceneClipboard != null && mVoxelChrome.Button(aRow, aState, "scene-paste", mVoxelIcons.tIcon.Paste, "Paste", "Paste objects | Ctrl+V")) { Paste(aState); }
			}
		);


		aP.AddListH(
			a => a with { MinSpacing = 4 },
			aRow =>
			{
				if (mVoxelChrome.Button(aRow, aState, "scene-focus", mVoxelIcons.tIcon.Fit, "Focus", "Focus selection | F"))
				{
					Focus(aState);
				}
				
				if (mVoxelChrome.Button(aRow, aState, "scene-duplicate", mVoxelIcons.tIcon.Duplicate, "Duplicate", "Duplicate selected objects"))
				{
					Duplicate(aState);
				}
				
				if (mVoxelChrome.Button(aRow, aState, "scene-remove", mVoxelIcons.tIcon.Delete, "Del", "Delete selection | Delete"))
				{
					Remove(aState);
				}
			}
		);

		if (Scene.Error != Scene.SourceError)
		{
			for (var Start = 0; Start < System.Math.Min(204, Scene.Error.Length); Start += 34)
			{
				aP.AddText(
					Scene.Error.Substring(Start, System.Math.Min(34, Scene.Error.Length - Start)),
					a =>
					a with
					{
						Color = new(255, 128, 128),
					}
				);
			}
		}

		
	}
}