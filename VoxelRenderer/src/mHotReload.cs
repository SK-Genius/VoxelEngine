using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using static mFileWatcher;

public static class mHotReload
{
	private sealed class tDLLContext() : System.Runtime.Loader.AssemblyLoadContext(isCollectible: true)
	{
		protected override Assembly? Load(AssemblyName aName) => null;
	}

	public sealed class tHotReload<tValue>
	where tValue : class
	{
		public tFileWatcher DLL_FileWatcher { get; }
		public tValue DLL { get; private set; }
		private tDLLContext? Context;
		public tBool HasNewDLL => this.DLL_FileWatcher.HasUpdated;

		public tHotReload(FileInfo aFile)
		{
			this.DLL_FileWatcher = new(aFile);
			this._LoadDLL();
		}

		[MemberNotNull(nameof(DLL))]
		public tHotReload<tValue> _LoadDLL()
		{
			this.Context?.Unload();
			this.Context = new();
			using var Source = new MemoryStream(File.ReadAllBytes(this.DLL_FileWatcher.File.FullName));
			
			var Module = this
			.Context.LoadFromStream(Source)
			.GetTypes()
			.Single(a => a.Name.EndsWith("_HotReload", StringComparison.Ordinal));
			
			var Factory = Module.GetMethod("Create") ?? throw new MissingMethodException(Module.FullName, "Create");
			this.DLL = Factory.CreateDelegate<Func<tValue>>()();
			this.DLL_FileWatcher.HasUpdated = false;
			return this;
		}
	}
}