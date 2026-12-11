using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

internal sealed class mVoxelEditorLaunch : IDisposable
{
	private const tInt32 cMaxPayload = 256 * 1024;
	private readonly SecurityIdentifier User;
	private readonly CancellationTokenSource Stop = new();
	private readonly NamedPipeServerStream Pipe;
	private readonly Task Listener;
	internal readonly ConcurrentQueue<tText[]> Requests = new();

	private mVoxelEditorLaunch(tText aName, SecurityIdentifier aUser, tText[] aPaths)
	{
		this.User = aUser;
		this.Pipe = new(aName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
		if (aPaths.Length > 0) { this.Requests.Enqueue(aPaths); }
		this.Listener = this.Listen();
	}

	internal static mVoxelEditorLaunch? Start(tText[] aArguments)
	{
		var Paths = aArguments.Where(a => !a.StartsWith("--", StringComparison.Ordinal) && IsDocument(a)).Select(a => Path.GetFullPath(a)).ToArray();
		using var User = WindowsIdentity.GetCurrent();
		using var ProcessInfo = Process.GetCurrentProcess();
		var Scope = $"{User.User!.Value}/{ProcessInfo.SessionId}/{AppContext.BaseDirectory.ToUpperInvariant()}";
		var Name = "VoxelEditor-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Scope)));

		// Serialize file launches until one of them has started listening.
		using var Gate = new Mutex(false, @"Local\" + Name);

		try { Gate.WaitOne(); }
		catch (AbandonedMutexException) { }

		try
		{
			return Paths.Length > 0 && Forward(Name, Paths) ? null : new(Name, User.User!, Paths);
		}
		finally { Gate.ReleaseMutex(); }
	}

	private static tBool IsDocument(tText aPath) => mVoxelSprite.IsFile(aPath) || mVoxelEnvironment.IsEnvironment(aPath);

	private static tBool Forward(tText aName, tText[] aPaths)
	{
		using var Client = new NamedPipeClientStream(".", aName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification);

		try { Client.Connect(500); }
		catch (TimeoutException) { return false; }

		Send(Client, aPaths).GetAwaiter().GetResult();
		return true;
	}

	private static async Task Send(NamedPipeClientStream aClient, tText[] aPaths)
	{
		var Payload = JsonSerializer.SerializeToUtf8Bytes(aPaths);
		if (Payload.Length > cMaxPayload) { throw new IOException("Too many file paths for one editor launch."); }

		using var Timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
		await aClient.WriteAsync(BitConverter.GetBytes(Payload.Length), Timeout.Token).ConfigureAwait(false);
		await aClient.WriteAsync(Payload, Timeout.Token).ConfigureAwait(false);
		var Reply = new tNat8[1];
		await aClient.ReadExactlyAsync(Reply, Timeout.Token).ConfigureAwait(false);
		if (Reply[0] != 1) { throw new IOException("The running editor rejected the file request."); }
	}

	private async Task Listen()
	{
		var Token = this.Stop.Token;

		while (!Token.IsCancellationRequested)
		{
			try
			{
				await this.Pipe.WaitForConnectionAsync(Token).ConfigureAwait(false);

				try
				{
					using var Timeout = CancellationTokenSource.CreateLinkedTokenSource(Token);
					Timeout.CancelAfter(TimeSpan.FromSeconds(3));
					await this.Receive(Timeout.Token).ConfigureAwait(false);
				}
				finally { this.Pipe.Disconnect(); }
			}
			catch (Exception Error) when (Error is IOException or OperationCanceledException or JsonException or UnauthorizedAccessException) { }
		}
	}

	private async Task Receive(CancellationToken aToken)
	{
		var Header = new tNat8[sizeof(tInt32)];
		await this.Pipe.ReadExactlyAsync(Header, aToken).ConfigureAwait(false);
		var Size = BitConverter.ToInt32(Header);
		if (Size is <= 0 or > cMaxPayload) { return; }

		// Keep the default token ACL (including restricted SIDs) and check the actual sender.
		var SameUser = false;

		this.Pipe.RunAsClient(
			() =>
			{
				using var Sender = WindowsIdentity.GetCurrent(true);
				SameUser = Sender?.User is { } Sid && this.User.Equals(Sid);
			}
		);

		if (!SameUser) { return; }

		var Payload = new tNat8[Size];
		await this.Pipe.ReadExactlyAsync(Payload, aToken).ConfigureAwait(false);
		var Paths = JsonSerializer.Deserialize<tText[]>(Payload);
		if (Paths is not { Length: > 0 } || !Paths.All(a => a != null && Path.IsPathFullyQualified(a) && IsDocument(a))) { return; }

		this.Requests.Enqueue(Paths);
		await this.Pipe.WriteAsync(new tNat8[] { 1 }, aToken).ConfigureAwait(false);
	}

	public void Dispose()
	{
		this.Stop.Cancel();
		this.Listener.GetAwaiter().GetResult();
		this.Pipe.Dispose();
		this.Stop.Dispose();
	}
}