using System.Collections.Generic;
using Microsoft.UI.Xaml.Automation.Peers;

namespace FluentMath.Controls
{
    // the display for a screen reader, as one text:
    // - name: the input line in words
    // - help text: the calculation line in words
    // (it has no children, since the drawn glyphs would read as loose pieces)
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
