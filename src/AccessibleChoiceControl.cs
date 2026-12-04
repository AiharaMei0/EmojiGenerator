using System;
using System.Drawing;
using System.Windows.Forms;

namespace EmojiGenerator
{
    internal abstract class AccessibleChoiceControl : Control
    {
        protected abstract int ChoiceCount { get; }
        protected abstract int CurrentChoice { get; }
        protected abstract string ChoiceName(int index);
        protected abstract Rectangle ChoiceBounds(int index);
        protected abstract void Choose(int index);

        private ChoiceList list;

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return list = new ChoiceList(this);
        }

        protected void NotifyChoiceChanged(int previous)
        {
            if (!IsHandleCreated) return;
            if (CurrentChoice >= 0)
            {
                AccessibilityNotifyClients(AccessibleEvents.Selection, CurrentChoice);
                if (Focused) AccessibilityNotifyClients(AccessibleEvents.Focus, CurrentChoice);
            }
            else if (previous >= 0)
                AccessibilityNotifyClients(AccessibleEvents.SelectionRemove, previous);
        }

        protected void NotifyChoicesReloaded()
        {
            if (list != null) list.Reset();
            if (!IsHandleCreated) return;
            AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
            NotifyChoiceChanged(-1);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            if (CurrentChoice >= 0) AccessibilityNotifyClients(AccessibleEvents.Focus, CurrentChoice);
        }

        private sealed class ChoiceList : ControlAccessibleObject
        {
            internal readonly AccessibleChoiceControl Control;
            private Choice[] children;

            internal ChoiceList(AccessibleChoiceControl owner) : base(owner) { Control = owner; }
            internal void Reset() { children = null; }
            internal bool IsCurrent(int index, Choice item)
            {
                return !Control.IsDisposed && children != null && index < Control.ChoiceCount &&
                    index < children.Length && children[index] == item;
            }

            public override AccessibleRole Role { get { return AccessibleRole.List; } }
            public override int GetChildCount() { return Control.ChoiceCount; }
            public override AccessibleObject GetChild(int index)
            {
                if (index < 0 || index >= GetChildCount()) return null;
                if (children == null || children.Length != GetChildCount()) children = new Choice[GetChildCount()];
                if (children[index] == null) children[index] = new Choice(this, index);
                return children[index];
            }
            public override AccessibleObject GetSelected() { return GetChild(Control.CurrentChoice); }
            public override AccessibleObject GetFocused() { return Control.Focused ? GetSelected() : null; }
        }

        private sealed class Choice : AccessibleObject
        {
            private readonly ChoiceList list;
            private readonly int index;
            internal Choice(ChoiceList list, int index) { this.list = list; this.index = index; }
            private bool Available { get { return list.IsCurrent(index, this); } }
            public override AccessibleObject Parent { get { return list; } }
            public override AccessibleRole Role { get { return AccessibleRole.ListItem; } }
            public override string Name { get { return Available ? list.Control.ChoiceName(index) : null; } }
            public override string DefaultAction { get { return "选择"; } }
            public override Rectangle Bounds
            {
                get
                {
                    var owner = list.Control;
                    if (!Available || !owner.IsHandleCreated || !owner.Visible) return Rectangle.Empty;
                    var visible = Rectangle.Intersect(owner.ClientRectangle, owner.ChoiceBounds(index));
                    return visible.Width > 0 && visible.Height > 0 ? owner.RectangleToScreen(visible) : Rectangle.Empty;
                }
            }
            public override AccessibleStates State
            {
                get
                {
                    if (!Available) return AccessibleStates.Unavailable | AccessibleStates.Offscreen;
                    var owner = list.Control;
                    var state = AccessibleStates.Selectable | AccessibleStates.Focusable;
                    if (!owner.Enabled) state |= AccessibleStates.Unavailable;
                    if (Bounds.IsEmpty) state |= AccessibleStates.Offscreen;
                    if (owner.CurrentChoice == index)
                        state |= AccessibleStates.Selected | (owner.Focused ? AccessibleStates.Focused : 0);
                    return state;
                }
            }
            public override void DoDefaultAction()
            {
                Select(AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection);
            }
            public override void Select(AccessibleSelection flags)
            {
                if (!Available || !list.Control.Enabled) return;
                if ((flags & AccessibleSelection.TakeFocus) != 0 && list.Control.CanFocus) list.Control.Focus();
                if ((flags & (AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0)
                    list.Control.Choose(index);
            }
        }
    }
}
