using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using ImGUI;
using ImGUI.SDL3;
using SDL3;
using static mVoxelEditorWin;

internal static class PixelFontChecks
{
	internal static tInt32 Run(mUIContext.tUIContext aContext, tText? aScreenshots)
	{
		var Checks = 0;
		void Check(tBool aValue, tText aMessage) { if (!aValue) { throw new Exception(aMessage); } Checks++; }
		var Previous = aContext.Font;
		var Font = mUIPixelFont.Load(Path.Combine(AppContext.BaseDirectory, cFontFile));
		aContext.Font = Font;
		
		try
		{
			Check(Font.Height == 32 && Font.Glyphs.Count == 95 && Font.Glyphs.ContainsKey(' ') && Font.Glyphs.ContainsKey('~'), "The 34 font atlas was not decoded as 95 proportional characters with 32-pixel cells.");
			Check(Font.Glyph('i').Width == 4 && Font.Glyph('W').Width == 26 && Font.Glyph(' ').Width == 8, "Atlas gutters did not preserve glyph widths or the blank space.");
			Check(Font.Glyph('\u00e4') == Font.Glyph('?'), "Unsupported characters need a visible fallback.");
			var Style = new mUIText.tStyle { Font = Font, Height = Font.Height };
			Check(Style.Width("iii") == 15 && Style.Width("WWW") == 81 && Style.Width("WiWi") == 64, "Proportional text measurements are incorrect.");
			Check(Style.Fit("WiWi", 50) == 2 && Style.HitIndex("WiWi", 27) == 1 && Style.HitIndex("WiWi", 58) == 3, "Fit or pointer positions still assume fixed-width characters.");
			var Value = "WiWi";
			mUICommands.tDrawGroup? Tree = null;
			
			void Draw(mUIInput.tSnapshot? aInput = null)
			{
				mUI.CreatePanel(
					aInput ?? mUIInput.tSnapshot.Empty,
					aContext,
					new(24, 30, 37),
					aRoot =>
					{
						aRoot.AddListV(
							a => a with { MinSpacing = 8 },
							aP =>
							{
								aP.AddText("Proportional pixel font: WiWi iii WWW 0123456789");
								aP.AddText("!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~");
								aP.AddButton(new("font-narrow"), "iii", a => a with { PaddingX = 4, PaddingY = 4 });
								aP.AddButton(new("font-wide"), "WWW", a => a with { PaddingX = 4, PaddingY = 4 });
								aP.AddTextInput(new("font-input"), ref Value, "Textauswahl", a => a with { Length = 120 });
								aP.UseText(new("font-paragraph"), "Wi", (aText, aTextPanel) => aTextPanel.AddText(aText));
							}
						);
						
						Tree = aRoot.RequireOpenPanel().Draw;
					}
				);
			}
			
			Draw();
			Draw();
			var Narrow = aContext.State.ElementRectsPrev[new("font-narrow")];
			var Wide = aContext.State.ElementRectsPrev[new("font-wide")];
			Check(Narrow.Size.X == 23 && Wide.Size.X == 89 && Narrow.Size.Y == 40, "Button bounds do not match their proportional labels.");
			var Paragraph = aContext.UIAutomation.Nodes.First(a => a.Id == new tUIId("font-paragraph")).TextParagraph!;
			Check(Paragraph.Fragments.Any(a => a.Bounds.Size.X == 32 && a.Bounds.Size.Y == 32), "Accessible text fragment bounds did not use glyph metrics.");
			var Field = aContext.State.ElementRectsPrev[new("font-input")];
			var MouseY = Field.Pos.Y + Font.Height + 4 + 12;
			Draw(mUIInput.tSnapshot.Empty with { Mouse = (Field.Pos.X + 8 + 27, MouseY), MouseLeftDown = true, MouseLeftPressed = true });
			Check(aContext.State.TextEdits[new("font-input")].Cursor == 1, "Clicking after W did not place the caret before i.");
			Draw(mUIInput.tSnapshot.Empty with { Mouse = (Field.Pos.X + 8 + 59, MouseY), MouseLeftDown = true });
			var Edit = aContext.State.TextEdits[new("font-input")];
			Check(Edit.Cursor == 3 && Edit.Anchor == 1, "Dragging over mixed-width characters did not select the expected range.");
			Check(Draws(Tree!).OfType<mUICommands.tFillRect>().Any(a => a.Color == new tUIColor(30, 90, 135) && a.Size.X == 32), "Text selection is not as wide as iW.");
			Draw(mUIInput.tSnapshot.Empty with { KeysPressed = [SDL.Keycode.Backspace] });
			Check(Value == "Wi", "Editing a proportional selection deleted the wrong characters.");
			Draw(mUIInput.tSnapshot.Empty with { KeysPressed = [SDL.Keycode.Z], KeysDown = [SDL.Keycode.LCtrl] });
			Check(Value == "WiWi", "Undo did not restore text and selection.");
			Value = new tText('W', 30) + "iii";
			Draw();
			var Texts = Draws(Tree!).OfType<mUICommands.tDrawText>().ToArray();
			Check(Texts.Any(a => a.Text.EndsWith("iii") && Style.Width(a.Text) <= 103) && aContext.UIAutomation.Nodes.Any(a => a.Id == new tUIId("font-input") && a.Value == Value), "Horizontal scrolling clipped the caret or truncated the accessible value.");

			SDL.GetCurrentRenderOutputSize(aContext.Renderer, out var W, out var H);
			var Target = SDL.CreateTexture(aContext.Renderer, SDL.PixelFormat.ARGB8888, SDL.TextureAccess.Target, W, H);
			
			try
			{
				SDL.SetRenderTarget(aContext.Renderer, Target);
				SDL.SetRenderScale(aContext.Renderer, aContext.Scale, aContext.Scale);
				Draw();
				var Surface = SDL.RenderReadPixels(aContext.Renderer, null);
				
				try
				{
					var Converted = SDL.ConvertSurface(Surface, SDL.PixelFormat.ARGB8888);
					
					try
					{
						var Info = Marshal.PtrToStructure<SDL.Surface>(Converted);
						var Row = new tInt32[Info.Width];
						var Foreground = 0;
						
						for (var Y = 0; Y < Font.Height * aContext.Scale; Y++)
						{
							Marshal.Copy(Info.Pixels + Y * Info.Pitch, Row, 0, Row.Length);
							Check(Row.All(a => (a & 0xffffff) is 0x181e25 or 0xe9eef4), "Font rendering leaked atlas gutters/background or interpolated pixel colors.");
							Foreground += Row.Count(a => (a & 0xffffff) == 0xe9eef4);
						}
						
						Check(Foreground > 100, "The pixel font did not draw tinted glyphs.");
					}
					finally { SDL.DestroySurface(Converted); }
					
					if (aScreenshots != null) { Directory.CreateDirectory(aScreenshots); Check(SDL.SaveBMP(Surface, Path.Combine(aScreenshots, "proportional-font.bmp")), "Font screenshot failed."); }
				}
				finally { SDL.DestroySurface(Surface); }
			}
			finally { SDL.SetRenderTarget(aContext.Renderer, IntPtr.Zero); SDL.DestroyTexture(Target); }
		}
		finally { aContext.Font = Previous; }
		
		return Checks;
	}

	private static IEnumerable<mUICommands.tDraw> Draws(mUICommands.tDrawGroup aGroup)
	{
		foreach (var Item in aGroup.Items)
		{
			yield return Item;
			if (Item is mUICommands.tDrawGroup Group) { foreach (var Child in Draws(Group)) { yield return Child; } }
		}
	}
}