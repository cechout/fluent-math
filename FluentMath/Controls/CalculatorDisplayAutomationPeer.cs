using System.Collections.Generic;
using Microsoft.UI.Xaml.Automation.Peers;

namespace FluentMath.Controls
{
    // the display as one text for a screen reader: the formula in words as its name, the calculation before it
    // as its help text; the glyphs the panels draw are left out, they read as loose pieces
    public sealed class CalculatorDisplayAutomationPeer : FrameworkElementAutomationPeer
    {
        private readonly CalculatorDisplay _owner;

        public CalculatorDisplayAutomationPeer(CalculatorDisplay owner) : base(owner)
        {
            _owner = owner;
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(CalculatorDisplay);

        protected override string GetNameCore() => _owner.SpokenFormula;

        protected override string GetHelpTextCore() => _owner.SpokenCalculation;

        protected override IList<AutomationPeer> GetChildrenCore() => new List<AutomationPeer>();

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;
    }
}
