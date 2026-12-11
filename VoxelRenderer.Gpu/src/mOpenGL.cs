using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Small, dependency-free WGL/compute binding. Calls belong to the owner thread; idle preview contexts support explicit transfer.
internal sealed class tOpenGL : IDisposable
{
	private static readonly IntPtr Library = NativeLibrary.Load("opengl32.dll");

	private sealed class tWindow : NativeWindow
	{
		public tWindow() =>
		this.CreateHandle(
			new CreateParams
			{
				Caption = "Voxel GPU",
				Width = 1,
				Height = 1,
				ClassStyle = 0x20,
			}
		);
	}

	[StructLayout(LayoutKind.Explicit, Size = 40)]
	private struct tPixelFormat
	{
		[FieldOffset(0)]
		public tNat16 Size;

		[FieldOffset(2)]
		public tNat16 Version;

		[FieldOffset(4)]
		public tNat32 Flags;

		[FieldOffset(9)]
		public tNat8 ColorBits;
	}

	[DllImport("user32.dll")]
	private static extern IntPtr GetDC(IntPtr aWindow);

	[DllImport("user32.dll")]
	private static extern tInt32 ReleaseDC(IntPtr aWindow, IntPtr aDC);

	[DllImport("gdi32.dll", SetLastError = true)]
	private static extern tInt32 ChoosePixelFormat(IntPtr aDC, ref tPixelFormat aFormat);

	[DllImport("gdi32.dll", SetLastError = true)]
	private static extern tBool SetPixelFormat(IntPtr aDC, tInt32 aIndex, ref tPixelFormat aFormat);

	[DllImport("gdi32.dll")]
	private static extern tInt32 GetPixelFormat(IntPtr aDC);

	[DllImport("gdi32.dll")]
	private static extern tInt32 DescribePixelFormat(IntPtr aDC, tInt32 aIndex, tNat32 aSize, ref tPixelFormat aFormat);

	[DllImport("opengl32.dll")]
	private static extern IntPtr wglCreateContext(IntPtr aDC);

	[DllImport("opengl32.dll")]
	private static extern tBool wglDeleteContext(IntPtr aContext);

	[DllImport("opengl32.dll")]
	private static extern tBool wglMakeCurrent(IntPtr aDC, IntPtr aContext);

	[DllImport("opengl32.dll")]
	private static extern IntPtr wglGetProcAddress(tText aName);

	[DllImport("opengl32.dll")]
	private static extern IntPtr wglGetCurrentContext();

	[DllImport("opengl32.dll")]
	private static extern IntPtr wglGetCurrentDC();

	[DllImport("opengl32.dll")]
	private static extern void glFlush();

	[DllImport("opengl32.dll")]
	private static extern IntPtr glGetString(tNat32 aName);

	[DllImport("opengl32.dll")]
	private static extern tNat32 glGetError();

	private delegate IntPtr tCreateContext(IntPtr aDC, IntPtr aShare, tInt32[] aAttributes);
	private delegate void tGenBuffers(tInt32 aCount, out tNat32 aBuffer);
	private delegate void tDeleteBuffers(tInt32 aCount, ref tNat32 aBuffer);
	private delegate void tBindBuffer(tNat32 aTarget, tNat32 aBuffer);
	private delegate void tBufferData(tNat32 aTarget, IntPtr aSize, IntPtr aData, tNat32 aUsage);
	private delegate void tBufferSubData(tNat32 aTarget, IntPtr aOffset, IntPtr aSize, IntPtr aData);
	private delegate void tBindImageTexture(
		tNat32 aUnit,
		tNat32 aTexture,
		tInt32 aLevel,
		tBool aLayered,
		tInt32 aLayer,
		tNat32 aAccess,
		tNat32 aFormat
	);
	private delegate IntPtr tFenceSync(tNat32 aCondition, tNat32 aFlags);
	private delegate void tWaitSync(IntPtr aSync, tNat32 aFlags, tNat64 aTimeout);
	private delegate void tDeleteSync(IntPtr aSync);
	private delegate void tGenTextures(tInt32 aCount, out tNat32 aTexture);
	private delegate void tBindTexture(tNat32 aTarget, tNat32 aTexture);
	private delegate void tTexImage2D(
		tNat32 aTarget,
		tInt32 aLevel,
		tInt32 aFormat,
		tInt32 aWidth,
		tInt32 aHeight,
		tInt32 aBorder,
		tNat32 aPixelFormat,
		tNat32 aType,
		IntPtr aData
	);
	private delegate void tDeleteTextures(tInt32 aCount, ref tNat32 aTexture);
	private delegate void tGetTexImage(tNat32 aTarget, tInt32 aLevel, tNat32 aFormat, tNat32 aType, IntPtr aData);
	private delegate void tTexParameteri(tNat32 aTarget, tNat32 aName, tInt32 aValue);
	private delegate void tGetBufferSubData(tNat32 aTarget, IntPtr aOffset, IntPtr aSize, IntPtr aData);
	private delegate void tBindBufferBase(tNat32 aTarget, tNat32 aIndex, tNat32 aBuffer);
	private delegate tNat32 tCreateShader(tNat32 aType);
	private delegate void tShaderSource(tNat32 aShader, tInt32 aCount, IntPtr aStrings, IntPtr aLengths);
	private delegate void tShaderCall(tNat32 aShader);
	private delegate void tGetStatus(tNat32 aObject, tNat32 aName, out tInt32 aValue);
	private delegate void tGetLog(tNat32 aObject, tInt32 aSize, out tInt32 aLength, StringBuilder aLog);
	private delegate tNat32 tCreateProgram();
	private delegate void tAttachShader(tNat32 aProgram, tNat32 aShader);
	private delegate tInt32 tGetUniformLocation(tNat32 aProgram, [MarshalAs(UnmanagedType.LPStr)] tText aName);
	private delegate void tUniform1i(tInt32 aLocation, tInt32 aValue);
	private delegate void tUniform3i(tInt32 aLocation, tInt32 aX, tInt32 aY, tInt32 aZ);
	private delegate void tDispatchCompute(tNat32 aX, tNat32 aY, tNat32 aZ);
	private delegate void tMemoryBarrier(tNat32 aBits);
	private delegate void tQueryCounter(tNat32 aQuery, tNat32 aTarget);
	private delegate void tQueryResult(tNat32 aQuery, tNat32 aName, out tNat64 aValue);

	private tWindow? Window;
	private readonly IntPtr SharedContext;
	private readonly IntPtr SharedDC;
	private tInt32 ThreadId = Environment.CurrentManagedThreadId;
	private readonly tInt32 SharedThreadId = Environment.CurrentManagedThreadId;
	private IntPtr WorkerFence;
	private IntPtr DC;
	private IntPtr Context;
	private tBool Disposed;
	private tNat32? PixelReadbackBuffer;
	private tInt32 ValidationReadDepth;
	private readonly List<tNat32> Buffers = new();
	private readonly List<tNat32> Programs = new();
	private readonly Dictionary<tNat32, tInt32> BufferSizes = new();
	private readonly Dictionary<(tNat32, tText), tInt32> Locations = new();
	private readonly tGenBuffers GenBuffers;
	private readonly tDeleteBuffers DeleteBuffers;
	private readonly tBindBuffer BindBuffer;
	private readonly tBufferData BufferData;
	private readonly tBufferSubData BufferSubData;
	private readonly tBindImageTexture BindImageTexture;
	private readonly tFenceSync FenceSync;
	private readonly tWaitSync WaitSync;
	private readonly tDeleteSync DeleteSync;
	private readonly tGenTextures GenTextures;
	private readonly tBindTexture BindTexture;
	private readonly tTexImage2D TexImage2D;
	private readonly tDeleteTextures DeleteTextures;
	private readonly tGetTexImage GetTexImage;
	private readonly tTexParameteri TexParameteri;
	private readonly tGetBufferSubData GetBufferSubData;
	private readonly tBindBufferBase BindBufferBase;
	private readonly tCreateShader CreateShader;
	private readonly tShaderSource ShaderSource;
	private readonly tShaderCall CompileShader;
	private readonly tShaderCall DeleteShader;
	private readonly tShaderCall LinkProgram;
	private readonly tShaderCall DeleteProgram;
	private readonly tShaderCall UseProgram;
	private readonly tGetStatus GetShaderiv;
	private readonly tGetStatus GetProgramiv;
	private readonly tGetLog GetShaderInfoLog;
	private readonly tGetLog GetProgramInfoLog;
	private readonly tCreateProgram CreateProgram;
	private readonly tAttachShader AttachShader;
	private readonly tGetUniformLocation GetUniformLocation;
	private readonly tUniform1i Uniform1i;
	private readonly tUniform3i Uniform3i;
	private readonly tDispatchCompute DispatchCompute;
	private readonly tMemoryBarrier MemoryBarrier;
	private tGenBuffers? GenQueries;
	private tQueryCounter? QueryCounter;
	private tGetStatus? GetQueryObject;
	private tQueryResult? GetQueryResult;
	public tText Name { get; private set; } = "OpenGL 4.3";

	private static T Load<T>(tText aName)
	where T : Delegate
	{
		var Address = wglGetProcAddress(aName);

		if (
			Address == IntPtr.Zero
			|| Address == new IntPtr(1)
			|| Address == new IntPtr(2)
			|| Address == new IntPtr(3)
			|| Address == new IntPtr(-1)
		)
		{
			if (!NativeLibrary.TryGetExport(Library, aName, out Address))
			{
				throw new NotSupportedException($"OpenGL function {aName} is unavailable. OpenGL 4.3 is required.");
			}
		}

		return Marshal.GetDelegateForFunctionPointer<T>(Address);
	}

	public tOpenGL(tBool aShareCurrent = false)
	{
		try
		{
			this.SharedContext = aShareCurrent ? wglGetCurrentContext() : IntPtr.Zero;
			this.SharedDC = aShareCurrent ? wglGetCurrentDC() : IntPtr.Zero;
			
			if (aShareCurrent && this.SharedContext == IntPtr.Zero)
			{
				throw new NotSupportedException("The UI must use the OpenGL renderer for direct GPU textures.");
			}

			if (!aShareCurrent)
			{
				this.Window = new();
				this.DC = GetDC(this.Window.Handle);
				
				var Format = new tPixelFormat
				{
					Size = (tNat16)Marshal.SizeOf<tPixelFormat>(),
					Version = 1,
					Flags = 0x24,
					ColorBits = 32,
				};
				
				var Index = ChoosePixelFormat(this.DC, ref Format);
				
				if (Index == 0 || !SetPixelFormat(this.DC, Index, ref Format))
				{
					throw new Win32Exception();
				}
				
				this.Context = wglCreateContext(this.DC);
				
				if (this.Context == IntPtr.Zero || !wglMakeCurrent(this.DC, this.Context))
				{
					throw new NotSupportedException("Cannot create an OpenGL context.");
				}
			}
			else
			{
				this.DC = this.SharedDC;
			}

			var Create = Load<tCreateContext>("wglCreateContextAttribsARB");
			var Modern = Create(this.DC, this.SharedContext, new[] { 0x2091, 4, 0x2092, 3, 0x9126, 1, 0 });
			
			if (Modern == IntPtr.Zero)
			{
				throw new NotSupportedException("The graphics driver does not support OpenGL 4.3 compute shaders.");
			}
			
			wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
			
			if (this.Context != IntPtr.Zero)
			{
				wglDeleteContext(this.Context);
			}
			
			this.Context = Modern;
			this.MakeCurrent();
			this.Name = $"OpenGL GPU: {Marshal.PtrToStringAnsi(glGetString(0x1F01))}";
			this.GenBuffers = Load<tGenBuffers>("glGenBuffers");
			this.DeleteBuffers = Load<tDeleteBuffers>("glDeleteBuffers");
			this.BindBuffer = Load<tBindBuffer>("glBindBuffer");
			this.BufferData = Load<tBufferData>("glBufferData");
			this.BufferSubData = Load<tBufferSubData>("glBufferSubData");
			this.BindImageTexture = Load<tBindImageTexture>("glBindImageTexture");
			this.FenceSync = Load<tFenceSync>("glFenceSync");
			this.WaitSync = Load<tWaitSync>("glWaitSync");
			this.DeleteSync = Load<tDeleteSync>("glDeleteSync");
			this.GenTextures = Load<tGenTextures>("glGenTextures");
			this.BindTexture = Load<tBindTexture>("glBindTexture");
			this.TexImage2D = Load<tTexImage2D>("glTexImage2D");
			this.DeleteTextures = Load<tDeleteTextures>("glDeleteTextures");
			this.GetTexImage = Load<tGetTexImage>("glGetTexImage");
			this.TexParameteri = Load<tTexParameteri>("glTexParameteri");
			this.GetBufferSubData = Load<tGetBufferSubData>("glGetBufferSubData");
			this.BindBufferBase = Load<tBindBufferBase>("glBindBufferBase");
			this.CreateShader = Load<tCreateShader>("glCreateShader");
			this.ShaderSource = Load<tShaderSource>("glShaderSource");
			this.CompileShader = Load<tShaderCall>("glCompileShader");
			this.DeleteShader = Load<tShaderCall>("glDeleteShader");
			this.LinkProgram = Load<tShaderCall>("glLinkProgram");
			this.DeleteProgram = Load<tShaderCall>("glDeleteProgram");
			this.UseProgram = Load<tShaderCall>("glUseProgram");
			this.GetShaderiv = Load<tGetStatus>("glGetShaderiv");
			this.GetProgramiv = Load<tGetStatus>("glGetProgramiv");
			this.GetShaderInfoLog = Load<tGetLog>("glGetShaderInfoLog");
			this.GetProgramInfoLog = Load<tGetLog>("glGetProgramInfoLog");
			this.CreateProgram = Load<tCreateProgram>("glCreateProgram");
			this.AttachShader = Load<tAttachShader>("glAttachShader");
			this.GetUniformLocation = Load<tGetUniformLocation>("glGetUniformLocation");
			this.Uniform1i = Load<tUniform1i>("glUniform1i");
			this.Uniform3i = Load<tUniform3i>("glUniform3i");
			this.DispatchCompute = Load<tDispatchCompute>("glDispatchCompute");
			this.MemoryBarrier = Load<tMemoryBarrier>("glMemoryBarrier");
		}
		catch
		{
			this.Dispose();
			throw;
		}
	}

	public readonly struct tScope(IntPtr aDC, IntPtr aContext) : IDisposable
	{
		public void Dispose()
		{
			if (wglGetCurrentContext() != aContext)
			{
				glFlush();
				wglMakeCurrent(aDC, aContext);
			}
		}
	}

	public tScope Enter()
	{
		var DC = wglGetCurrentDC();
		var Context = wglGetCurrentContext();
		// The previous SDL frame may still sample the shared output texture.
		// Order its reads before new compute writes without waiting on the CPU.
		var Fence = this.SharedContext != IntPtr.Zero && Context == this.SharedContext ? this.Fence() : IntPtr.Zero;
		
		if (Fence != IntPtr.Zero)
		{
			glFlush();
		}
		
		this.MakeCurrent();
		
		if (Fence != IntPtr.Zero)
		{
			this.WaitSync(Fence, 0, tNat64.MaxValue);
			this.DeleteSync(Fence);
		}
		
		return new(DC, Context);
	}

	public void RestoreShared()
	{
		if (this.SharedContext != IntPtr.Zero && Environment.CurrentManagedThreadId == this.SharedThreadId)
		{
			glFlush();
			wglMakeCurrent(this.SharedDC, this.SharedContext);
		}
	}

	public IntPtr Fence() => this.FenceSync(0x9117, 0);

	internal tNat32 NewTimingQuery()
	{
		this.GenQueries ??= Load<tGenBuffers>("glGenQueries");
		this.GenQueries(1, out var Query);
		return Query;
	}

	internal void Timestamp(tNat32 aQuery) => (this.QueryCounter ??= Load<tQueryCounter>("glQueryCounter"))(aQuery, 0x8E28);

	internal tBool TimingQueryReady(tNat32 aQuery)
	{
		(this.GetQueryObject ??= Load<tGetStatus>("glGetQueryObjectiv"))(aQuery, 0x8867, out var Ready);
		return Ready != 0;
	}

	internal tNat64 TimingTimestamp(tNat32 aQuery)
	{
		(this.GetQueryResult ??= Load<tQueryResult>("glGetQueryObjectui64v"))(aQuery, 0x8866, out var Result);
		return Result;
	}


	public void WaitShared(IntPtr aFence)
	{
		if (Environment.CurrentManagedThreadId != this.SharedThreadId)
		{
			using var Scope = this.Enter();
			
			if (this.WorkerFence != IntPtr.Zero)
			{
				this.DeleteSync(this.WorkerFence);
			}
			
			this.WorkerFence = aFence;
			glFlush();
			return;
		}

		this.RestoreShared();
		this.WaitSync(aFence, 0, tNat64.MaxValue);
		this.DeleteSync(aFence);
	}

	// Transfer an idle, explicitly shared context once to its dedicated loader.
	// SDL and its context remain owned by the UI thread throughout.
	public void ReleaseToWorker()
	{
		if (this.SharedContext == IntPtr.Zero || Environment.CurrentManagedThreadId != this.ThreadId)
		{
			throw new InvalidOperationException("Only the owner may transfer a shared GPU context.");
		}
		
		this.RestoreShared();
		this.ThreadId = 0;
	}

	public void AdoptWorker()
	{
		if (System.Threading.Interlocked.CompareExchange(ref this.ThreadId, Environment.CurrentManagedThreadId, 0) != 0)
		{
			throw new InvalidOperationException("The GPU context already has an owner.");
		}
		
		// A shared DC cannot be current on the UI and loader concurrently. Keep
		// the share group, but give the loader its own window/DC and pixel format.
		this.Window = new();
		this.DC = GetDC(this.Window.Handle);
		var Format = new tPixelFormat { Size = (tNat16)Marshal.SizeOf<tPixelFormat>(), Version = 1 };
		var Index = GetPixelFormat(this.SharedDC);
		
		if (
			DescribePixelFormat(this.SharedDC, Index, (tNat32)Marshal.SizeOf<tPixelFormat>(), ref Format) == 0
			|| !SetPixelFormat(this.DC, Index, ref Format)
		)
		{
			throw new Win32Exception();
		}
	}

	public IntPtr SharedAllocationFence()
	{
		if (Environment.CurrentManagedThreadId != this.SharedThreadId || wglGetCurrentContext() != this.SharedContext)
		{
			throw new InvalidOperationException("Allocate preview textures on the UI thread.");
		}
		
		var Fence = this.Fence();
		glFlush();
		return Fence;
	}

	public void WaitWorkerAllocation(IntPtr aFence)
	{
		using var Scope = this.Enter();
		this.WaitSync(aFence, 0, tNat64.MaxValue);
		this.DeleteSync(aFence);
	}

	public IntPtr TakeWorkerFence()
	{
		var Fence = this.WorkerFence;
		this.WorkerFence = IntPtr.Zero;
		return Fence;
	}

	public void PublishWorkerFence(IntPtr aFence)
	{
		if (Environment.CurrentManagedThreadId != this.SharedThreadId || wglGetCurrentContext() != this.SharedContext)
		{
			throw new InvalidOperationException("Publish previews on the UI thread.");
		}
		
		// A GPU-side dependency, without a CPU wait or image/status readback.
		if (aFence != IntPtr.Zero)
		{
			this.WaitSync(aFence, 0, tNat64.MaxValue);
			this.DeleteSync(aFence);
		}
	}

	public void Barrier(tNat32 aBits) => this.MemoryBarrier(aBits);

	public void Image(tNat32 aTexture) => this.BindImageTexture(0, aTexture, 0, false, 0, 0x88B9, 0x8058);

	public void ReadImage(tNat32 aTexture, tNat32 aBinding = 1) => this.BindImageTexture(aBinding, aTexture, 0, false, 0, 0x88B8, 0x8058);

	public tNat32 NewTexture(tInt32 aWidth, tInt32 aHeight)
	{
		this.GenTextures(1, out var Texture);
		this.BindTexture(0x0DE1, Texture);
		this.TexParameteri(0x0DE1, 0x2801, 0x2600);
		this.TexParameteri(0x0DE1, 0x2800, 0x2600);
		this.TexParameteri(0x0DE1, 0x813D, 0);
		this.TexImage2D(0x0DE1, 0, 0x8058, aWidth, aHeight, 0, 0x1908, 0x1401, IntPtr.Zero);
		return Texture;
	}

	public void FreeTexture(tNat32 aTexture)
	{
		if (aTexture != 0)
		{
			this.DeleteTextures(1, ref aTexture);
		}
	}

	public void ReadTexture(tNat32 aTexture, IntPtr aPixels)
	{
		this.RequireValidationRead();
		this.MemoryBarrier(0x100 | 0x20);
		this.BindTexture(0x0DE1, aTexture);
		this.GetTexImage(0x0DE1, 0, 0x80E1, 0x1401, aPixels);
		this.Check();
	}

	public tInt64 BufferReadBytes { get; private set; }
	public tInt64 BufferCopyBytes => 0;

	public void RestrictReadbacksToPixel(tNat32 aPixelBuffer) => this.PixelReadbackBuffer = aPixelBuffer;

	private void RequireValidationRead()
	{
		if (this.PixelReadbackBuffer != null && this.ValidationReadDepth == 0)
		{
			throw new InvalidOperationException("Only the mouse pixel may leave the resident GPU pipeline.");
		}
	}

	public IDisposable ValidationReadback()
	{
		this.ValidationReadDepth++;
		return new tValidationRead(this);
	}

	private sealed class tValidationRead(tOpenGL aOwner) : IDisposable
	{
		public void Dispose() => aOwner.ValidationReadDepth--;
	}

	public void Update(tNat32 aBuffer, IntPtr aData, tInt32 aBytes, tInt32 aOffset = 0)
	{
		this.BindBuffer(0x90D2, aBuffer);
		this.BufferSubData(0x90D2, aOffset, aBytes, aData);
		this.Check();
	}

	public unsafe void Update(tNat32 aBuffer, tInt32[] aData)
	{
		fixed (tInt32* P = aData)
		{
			this.Update(aBuffer, (IntPtr)P, aData.Length * 4);
		}
	}

	public unsafe void UploadVoxels(tNat32 aBuffer, mVoxelRenderer.tColor[,,] aData)
	{
		this.Allocate(aBuffer, (aData.Length + 3) & ~3);
		
		fixed (mVoxelRenderer.tColor* P = aData)
		{
			this.Update(aBuffer, (IntPtr)P, aData.Length);
		}
	}

	public tInt64 ContextActivations { get; private set; }

	public void MakeCurrent()
	{
		ObjectDisposedException.ThrowIf(this.Disposed, this);
		
		if (Environment.CurrentManagedThreadId != this.ThreadId)
		{
			throw new InvalidOperationException("Use the GPU renderer on its creating thread.");
		}
		
		if (wglGetCurrentContext() != this.Context)
		{
			if (!wglMakeCurrent(this.DC, this.Context)) { throw new InvalidOperationException("Cannot activate the GPU context."); }
			this.ContextActivations++;
		}
	}

	public tNat32 NewBuffer()
	{
		this.GenBuffers(1, out var Buffer);
		this.Buffers.Add(Buffer);
		return Buffer;
	}

	public void FreeBuffer(tNat32 aBuffer)
	{
		if (this.Buffers.Remove(aBuffer))
		{
			this.BufferSizes.Remove(aBuffer);
			this.DeleteBuffers(1, ref aBuffer);
		}
	}

	public void Allocate(tNat32 aBuffer, tInt32 aBytes)
	{
		aBytes = Math.Max(4, aBytes);
		
		if (this.BufferSizes.TryGetValue(aBuffer, out var Size) && Size == aBytes)
		{
			return;
		}
		
		this.BindBuffer(0x90D2, aBuffer);
		this.BufferData(0x90D2, aBytes, IntPtr.Zero, 0x88E8);
		this.Check();
		this.BufferSizes[aBuffer] = aBytes;
	}

	public unsafe void Upload(tNat32 aBuffer, tInt32[] aValues)
	{
		this.BindBuffer(0x90D2, aBuffer);
		
		fixed (tInt32* Values = aValues)
		{
			this.BufferData(0x90D2, Math.Max(4, checked(aValues.Length * 4)), (IntPtr)Values, 0x88E8);
		}
		
		this.Check();
		this.BufferSizes[aBuffer] = Math.Max(4, checked(aValues.Length * 4));
	}

	public unsafe void Read(tNat32 aBuffer, tInt32[] aValues)
	{
		fixed (tInt32* Values = aValues)
		{
			this.Read(aBuffer, (IntPtr)Values, checked(aValues.Length * 4));
		}
	}

	public void Read(tNat32 aBuffer, IntPtr aDestination, tInt32 aBytes, tInt32 aOffset = 0)
	{
		if (this.PixelReadbackBuffer != null && (aBuffer != this.PixelReadbackBuffer || aBytes != 32 || aOffset != 0))
		{
			this.RequireValidationRead();
		}
		
		this.MemoryBarrier(0x200 | 0x2000); // buffer update + shader storage visibility
		this.BindBuffer(0x90D2, aBuffer);
		this.GetBufferSubData(0x90D2, aOffset, aBytes, aDestination);
		this.BufferReadBytes += aBytes;
		this.Check();
	}

	public void Bind(tNat32 aIndex, tNat32 aBuffer) => this.BindBufferBase(0x90D2, aIndex, aBuffer);

	public void Use(tNat32 aProgram) => this.UseProgram(aProgram);

	public void Set(tNat32 aProgram, tText aName, tInt32 aValue) => this.Uniform1i(this.Location(aProgram, aName), aValue);

	public void Set(tNat32 aProgram, tText aName, tInt32 aX, tInt32 aY, tInt32 aZ = 0) =>
	this.Uniform3i(this.Location(aProgram, aName), aX, aY, aZ);

	private tInt32 Location(tNat32 aProgram, tText aName)
	{
		if (!this.Locations.TryGetValue((aProgram, aName), out var Location))
		{
			Location = this.GetUniformLocation(aProgram, aName);
			this.Locations.Add((aProgram, aName), Location);
		}

		return Location;
	}

	public void Dispatch(tInt32 aWidth, tInt32 aHeight = 1)
	{
		if (aWidth <= 0 || aHeight <= 0)
		{
			return;
		}
		
		this.DispatchCompute((tNat32)((aWidth + 7) / 8), (tNat32)((aHeight + 7) / 8), 1);
		this.MemoryBarrier(0x2000);
		this.Check();
	}

	public void Dispatch(tInt32 aWidth, tInt32 aHeight, tInt32 aDepth)
	{
		if (aWidth <= 0 || aHeight <= 0 || aDepth <= 0)
		{
			return;
		}
		
		this.DispatchCompute((tNat32)((aWidth + 7) / 8), (tNat32)((aHeight + 7) / 8), (tNat32)aDepth);
		this.MemoryBarrier(0x2000);
		this.Check();
	}

	public unsafe tNat32 Compile(tText aSource)
	{
		var Shader = this.CreateShader(0x91B9);
		var Program = 0u;

		try
		{
			var Bytes = Encoding.UTF8.GetBytes(aSource + '\0');

			fixed (tNat8* Source = Bytes)
			{
				var Pointer = (IntPtr)Source;
				this.ShaderSource(Shader, 1, (IntPtr)(&Pointer), IntPtr.Zero);
			}

			this.CompileShader(Shader);
			this.GetShaderiv(Shader, 0x8B81, out var Compiled);

			if (Compiled == 0)
			{
				var Log = new StringBuilder(8192);
				this.GetShaderInfoLog(Shader, Log.Capacity, out _, Log);
				throw new InvalidOperationException($"GPU shader compilation failed: {Log}");
			}

			Program = this.CreateProgram();
			this.AttachShader(Program, Shader);
			this.LinkProgram(Program);
			this.GetProgramiv(Program, 0x8B82, out var Linked);

			if (Linked == 0)
			{
				var Log = new StringBuilder(8192);
				this.GetProgramInfoLog(Program, Log.Capacity, out _, Log);
				throw new InvalidOperationException($"GPU shader linking failed: {Log}");
			}

			this.Programs.Add(Program);
			return Program;
		}
		catch
		{
			if (Program != 0)
			{
				this.DeleteProgram(Program);
			}
			
			throw;
		}
		finally
		{
			this.DeleteShader(Shader);
		}
	}

	private void Check()
	{
		var Error = glGetError();
		
		if (Error != 0)
		{
			throw new InvalidOperationException($"OpenGL error 0x{Error:X}.");
		}
	}

	public void Dispose()
	{
		if (this.Disposed)
		{
			return;
		}
		
		if (Environment.CurrentManagedThreadId != this.ThreadId)
		{
			throw new InvalidOperationException("Dispose the GPU renderer on its creating thread.");
		}

		if (this.Context != IntPtr.Zero)
		{
			wglMakeCurrent(this.DC, this.Context);
			
			foreach (var Program in this.Programs)
			{
				this.DeleteProgram(Program);
			}
			
			foreach (var Buffer in this.Buffers)
			{
				var Value = Buffer;
				this.DeleteBuffers(1, ref Value);
			}
			
			wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
			wglDeleteContext(this.Context);
		}

		if (this.SharedContext != IntPtr.Zero && Environment.CurrentManagedThreadId == this.SharedThreadId)
		{
			wglMakeCurrent(this.SharedDC, this.SharedContext);
		}
		
		if (this.Window != null)
		{
			if (this.DC != IntPtr.Zero)
			{
				ReleaseDC(this.Window.Handle, this.DC);
			}
			
			this.Window.DestroyHandle();
		}
		
		this.Disposed = true;
	}
}