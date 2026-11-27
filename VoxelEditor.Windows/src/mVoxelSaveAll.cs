using System.Collections.Generic;
using System.Linq;
using ImGUI.SDL3;
using static mVoxelEditorWin;

internal static partial class mVoxelEditorFiles
{
	internal sealed class tSaveAll
	{
		internal readonly Queue<tInt32> Documents = new();
		internal tInt32 OriginalId;
		internal mVoxelWorkspace.tTab OriginalTab;
	}

	internal static void SaveAll(tWindowState aState, mUIContext.tUIContext aContext)
	{
		CancelInteraction(aState);
		mVoxelDocuments.Capture(aState);
		
		var Batch = new tSaveAll
		{
			OriginalId = aState.ActiveDocument >= 0 ? aState.Documents[aState.ActiveDocument].Id : -1,
			OriginalTab = aState.WorkspaceTab,
		};
		
		foreach (var Doc in aState.Documents.Where(a => a.Editor.Revision != a.SavedRevision))
		{
			Batch.Documents.Enqueue(Doc.Id);
		}
		
		aState.File.SaveAll = Batch;
		NextSaveAll(aState, aContext);
	}

	private static void NextSaveAll(tWindowState aState, mUIContext.tUIContext aContext)
	{
		if (aState.File.SaveAll is not { } Batch)
		{
			return;
		}

		while (Batch.Documents.TryDequeue(out var Id))
		{
			var Index = aState.Documents.FindIndex(a => a.Id == Id);
			
			if (Index < 0)
			{
				continue;
			}
			
			mVoxelDocuments.Activate(aState, Index);
			Save(aState, aContext);
			return;
		}

		aState.File.SaveAll = null;
		var Original = aState.Documents.FindIndex(a => a.Id == Batch.OriginalId);
		
		if (Original >= 0)
		{
			mVoxelDocuments.Activate(aState, Original);
		}
		
		if (Batch.OriginalTab != mVoxelWorkspace.tTab.Document)
		{
			mVoxelWorkspace.Show(aState, Batch.OriginalTab);
		}
	}
}