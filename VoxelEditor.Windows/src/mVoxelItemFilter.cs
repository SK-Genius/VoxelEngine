using ImGUI;
using ImGUI.SDL3;

internal static class mVoxelItemFilter
{
	internal enum tKind
	{
		All,
		Voxels,
		Groups,
	}

	private static readonly (tKind Kind, tText Label)[] cOptions =
	[
		(tKind.All, "All"),
		(tKind.Voxels, "Voxel"),
		(tKind.Groups, "Groups"),
	];

	internal static tBool Matches(tKind aKind, tBool aGroup) =>
	aKind switch
	{
		tKind.Voxels => !aGroup,
		tKind.Groups => aGroup,
		_ => true,
	};

	internal static tKind Draw(mRef.tRef<tUIPanel> aPanel, tText aPrefix, tKind aKind)
	{
		var Selected = aKind;
		
		aPanel.AddListH(
			a => a with { MinSpacing = 6 },
			aRow =>
			{
				foreach (var (Kind, Label) in cOptions)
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