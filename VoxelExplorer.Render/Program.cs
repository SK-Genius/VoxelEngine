internal static class Program
{
	private static int Main(string[] aArgs)
	{
		if (aArgs.Length != 3 || !int.TryParse(aArgs[2], out var Size) || Size < 1 || Size > 1024) { return 2; }
		var Output = aArgs[1];
		
		try
		{
			var Input = Path.GetFullPath(aArgs[0]);
			Output = Path.GetFullPath(Output);
			// The renderer loads its pattern and hot-reload module relative to cwd.
			Directory.SetCurrentDirectory(AppContext.BaseDirectory);
			var Pixels = Preview.Render(Input, Size);
			Preview.WriteBitmap(Output, Pixels, Size);
			return 0;
		}
		catch (Exception Error)
		{
			try { File.WriteAllText(Output + ".error", Error.Message); }
			catch (IOException) { }
			catch (UnauthorizedAccessException) { }
			
			return 1;
		}
	}
}