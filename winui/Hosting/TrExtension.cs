// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at http://mozilla.org/MPL/2.0/.

using Microsoft.UI.Xaml.Markup;

namespace WinDynamicDesktop.Hosting
{
    /// <summary>Translates text in XAML with upstream's catalogs: Content="{h:Tr Text='Apply'}"</summary>
    [MarkupExtensionReturnType(ReturnType = typeof(string))]
    public sealed partial class TrExtension : MarkupExtension
    {
        public string Text { get; set; }

        protected override object ProvideValue()
        {
            return Localization.GetTranslation(Text);
        }
    }
}
