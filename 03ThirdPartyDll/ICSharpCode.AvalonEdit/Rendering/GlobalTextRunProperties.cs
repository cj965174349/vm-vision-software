// Copyright (c) AlphaSierraPapa for the SharpDevelop Team (for details please see \doc\copyright.txt)
// This code is distributed under the GNU LGPL (for details please see \doc\license.txt)

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;

namespace ICSharpCode.AvalonEdit.Rendering
{
	sealed class GlobalTextRunProperties : TextRunProperties
	{
		internal Typeface typeface;
		internal double fontRenderingEmSize;
		internal Brush foregroundBrush;
		internal Brush backgroundBrush;
		internal System.Globalization.CultureInfo cultureInfo;
		
		public override Typeface Typeface => typeface;
		public override double FontRenderingEmSize => fontRenderingEmSize;
		public override double FontHintingEmSize => fontRenderingEmSize;
		public override TextDecorationCollection TextDecorations => null;
		public override Brush ForegroundBrush => foregroundBrush;
		public override Brush BackgroundBrush => backgroundBrush;
		public override System.Globalization.CultureInfo CultureInfo => cultureInfo;
		public override TextEffectCollection TextEffects => null;
	}
}
