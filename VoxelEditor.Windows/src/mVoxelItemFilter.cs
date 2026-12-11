using ImGUI;
using ImGUI.SDL3;
using System.Linq;

internal static class mVoxelItemFilter
{
	internal enum tKind
	{
		All,
		Voxels,
		Groups,
		Scenes,
	}

	private static readonly (tKind Kind, tText Label)[] cOptions =
	[
		(tKind.All, "All"),
		(tKind.Voxels, "Voxel"),
		(tKind.Groups, "Groups"),
		(tKind.Scenes, "Scenes"),
	];

	internal static tBool Matches(tKind aKind, tText aPath) =>
	aKind switch
	{
		tKind.Voxels => mVoxelSprite.IsFile(aPath),
		tKind.Groups => mVoxelGroups.IsGroup(aPath),
		tKind.Scenes => !mVoxelGroups.IsGroup(aPath) && mVoxelEnvironment.IsEnvironment(aPath),
		_ => true,
	};

	internal static tKind Draw(mRef.tRef<tUIPanel> aPanel, tText aPrefix, tKind aKind, tBool aIncludeScenes = false)
	{
		var Selected = aKind;
		
		aPanel.AddListH(
			a => a with { MinSpacing = 6 },
			aRow =>
			{
				foreach (var (Kind, Label) in cOptions.Take(aIncludeScenes ? cOptions.Length : cOptions.Length - 1))
				{
					if (
						aRow.AddButton(
							new(aPrefix + Kind),
							Label,
							a => a with
							{
								BackgroundStyle = a.BackgroundStyle with
								{
									Color = aKind == Kind ? new(30, 131, 188) : new(35, 50, 63),
								},
							}
						)
					) { Selected = Kind; }
				}
			}
		);
		
		return Selected;
	}
}