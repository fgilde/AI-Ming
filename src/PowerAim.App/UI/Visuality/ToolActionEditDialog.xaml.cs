using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PowerAim.Config;
using PowerAim.Extensions;
using PowerAim.Input;
using PowerAim.UI.UILibrary;
using Nextended.UI.WPF.Extensions;

namespace PowerAim.UI.Visuality;

/// <summary>
///     Edits one <see cref="ToolAction"/>. Because the action type is polymorphic, a type dropdown at
///     the top swaps the concrete action instance (MoveMouse / Click / SendKeys / RunExe / Delay /
///     SetVar / HttpRequest) and the field area below is rebuilt for that type. Below the type-specific
///     fields every action also gets a "Run only if …" guard section. Mirrors
///     <c>AutoPlayActionEditDialog</c>'s dynamic-UI approach. The (possibly swapped) instance is exposed
///     as <see cref="Action"/> on save.
/// </summary>
public partial class ToolActionEditDialog : BaseDialog
{
    private enum Kind { MoveMouse, Click, SendKeys, RunExe, Delay, SetVar, HttpRequest }

    private ToolAction _action = new MoveMouseAction();

    public ToolActionEditDialog()
    {
        InitializeComponent();
        DataContext = this;
    }

    public ToolAction Action
    {
        get => _action;
        set
        {
            _action = value ?? new MoveMouseAction();
            _action.BeginEdit();
            BuildTypeDropdown();
            BuildFields();
        }
    }

    private static Kind KindOf(ToolAction a) => a switch
    {
        MoveMouseAction => Kind.MoveMouse,
        ClickAction => Kind.Click,
        SendKeysAction => Kind.SendKeys,
        RunExeAction => Kind.RunExe,
        DelayAction => Kind.Delay,
        SetVarAction => Kind.SetVar,
        HttpRequestAction => Kind.HttpRequest,
        _ => Kind.MoveMouse
    };

    private static ToolAction Create(Kind k) => k switch
    {
        Kind.MoveMouse => new MoveMouseAction(),
        Kind.Click => new ClickAction(),
        Kind.SendKeys => new SendKeysAction(),
        Kind.RunExe => new RunExeAction(),
        Kind.Delay => new DelayAction(),
        Kind.SetVar => new SetVarAction(),
        Kind.HttpRequest => new HttpRequestAction(),
        _ => new MoveMouseAction()
    };

    private bool _buildingType;

    private void BuildTypeDropdown()
    {
        TypeHost.RemoveAll();
        // The combo auto-selects its first item while populating, raising Selected synchronously.
        // Without this guard that spurious onSelect would swap an existing action (e.g. SendKeys) to a
        // fresh MoveMouse and discard its data the moment the editor opens.
        _buildingType = true;
        TypeHost.AddDropdown(Locale.ToolActionType, KindOf(_action), kind =>
        {
            if (_buildingType || kind == KindOf(_action)) return;
            var carryGuard = _action.Condition;   // keep the "Run only if …" guard across a type swap
            _action = Create(kind);
            _action.Condition = carryGuard;
            _action.BeginEdit();
            BuildFields();
        }, dropdown => dropdown.BorderBrush = dropdown.Background = Brushes.Transparent).WithInfo(Locale.ToolActionTypeInfo);
        _buildingType = false;
    }

    private void BuildFields()
    {
        FieldsHost.RemoveAll();
        switch (_action)
        {
            case MoveMouseAction mv:
                AddBool(FieldsHost, Locale.ToolMoveRelative, mv, nameof(MoveMouseAction.Relative), info: Locale.ToolMoveRelativeInfo);
                AddText(FieldsHost, Locale.ToolMoveX, mv, nameof(MoveMouseAction.X), info: Locale.ToolMoveXYInfo);
                AddText(FieldsHost, Locale.ToolMoveY, mv, nameof(MoveMouseAction.Y), info: Locale.ToolMoveXYInfo);
                break;

            case ClickAction c:
                FieldsHost.AddDropdown(Locale.ToolClickButton, c.Button, v => c.Button = v);
                FieldsHost.AddDropdown(Locale.ToolPressMode, c.Mode, v => c.Mode = v).WithInfo(Locale.ToolPressModeInfo);
                break;

            case SendKeysAction sk:
                // Same control as ActionTrigger's action keys: allow duplicates + record-sequence
                // (captures per-key timing into MinTime), plus the Sequential/Simultaneous choice.
                var mkc = FieldsHost.AddMultiKeyChanger(Locale.ToolSendKeysLabel, "", m =>
                {
                    m.AllowDuplicates = true;
                    m.CanRecordSequence = true;
                }).WithInfo(Locale.ToolSendKeysInfo);
                mkc.Keys = sk.Keys;
                FieldsHost.AddDropdown(Locale.ToolSendExecutionMode, sk.ExecutionMode, v => sk.ExecutionMode = v).WithInfo(Locale.ToolSendExecutionModeInfo);
                FieldsHost.AddDropdown(Locale.ToolPressMode, sk.Mode, v => sk.Mode = v).WithInfo(Locale.ToolPressModeInfo);
                break;

            case RunExeAction r:
                AddText(FieldsHost, Locale.ToolExePath, r, nameof(RunExeAction.Path), browse: true);
                AddText(FieldsHost, Locale.ToolExeArgs, r, nameof(RunExeAction.Args));
                AddBool(FieldsHost, Locale.ToolExeAsAdmin, r, nameof(RunExeAction.AsAdmin), info: Locale.ToolExeAsAdminInfo);
                AddBool(FieldsHost, Locale.ToolExeWaitForExit, r, nameof(RunExeAction.WaitForExit), info: Locale.ToolExeWaitForExitInfo);
                break;

            case DelayAction d:
                AddText(FieldsHost, Locale.ToolDelayMs, d, nameof(DelayAction.Milliseconds), info: Locale.ToolDelayMsInfo);
                break;

            case SetVarAction sv:
                AddText(FieldsHost, Locale.ToolSetVarName, sv, nameof(SetVarAction.Name), info: Locale.ToolSetVarInfo);
                AddText(FieldsHost, Locale.ToolSetVarValue, sv, nameof(SetVarAction.Value), info: Locale.ToolSetVarInfo);
                break;

            case HttpRequestAction h:
                FieldsHost.AddDropdown(Locale.ToolHttpMethod, h.Method, v => h.Method = v);
                AddText(FieldsHost, Locale.ToolHttpUrl, h, nameof(HttpRequestAction.Url));
                AddText(FieldsHost, Locale.ToolHttpBody, h, nameof(HttpRequestAction.Body), info: Locale.ToolHttpBodyInfo);
                AddText(FieldsHost, Locale.ToolHttpHeaders, h, nameof(HttpRequestAction.Headers), info: Locale.ToolHttpHeadersInfo);
                AddText(FieldsHost, Locale.ToolHttpStoreVar, h, nameof(HttpRequestAction.StoreVar), info: Locale.ToolHttpStoreVarInfo);
                break;
        }

        AddGuardSection();
    }

    /// <summary>
    ///     The per-action guard ("Run only if …"). Shown for every action type: pick an operator (leave
    ///     it on <c>always</c> to run unconditionally) and the two values to compare. Both values support
    ///     <c>{token}</c> substitution, so this is how "if var1 is true → X, else → Y" is built — give X
    ///     the guard <c>{var1} is true</c> and Y the guard <c>{var1} is false</c>.
    /// </summary>
    private void AddGuardSection()
    {
        FieldsHost.Add<Border>(b =>
        {
            b.Height = 1;
            b.Margin = new Thickness(0, 16, 0, 4);
            b.Background = PowerAimUIExtensions.LookupBrush("FluentStroke", Colors.Gray);
        });
        FieldsHost.Add<Label>(l =>
        {
            l.Content = Locale.ToolGuardHeader;
            l.FontSize = 13;
            l.FontWeight = FontWeights.SemiBold;
            l.Padding = new Thickness(0);
            l.Margin = new Thickness(2, 2, 0, 0);
            l.Foreground = PowerAimUIExtensions.LookupBrush("FluentTextPrimary", Colors.White);
        });
        FieldsHost.Add<TextBlock>(t =>
        {
            t.Text = Locale.ToolGuardHint;
            t.TextWrapping = TextWrapping.Wrap;
            t.FontSize = 11;
            t.Opacity = 0.7;
            t.Margin = new Thickness(2, 0, 0, 2);
            t.Foreground = PowerAimUIExtensions.LookupBrush("FluentTextPrimary", Colors.White);
        });

        var cond = _action.Condition;
        FieldsHost.AddDropdown(Locale.ToolGuardOperator, cond.Op, v => cond.Op = v).WithInfo(Locale.ToolGuardInfo);
        AddText(FieldsHost, Locale.ToolGuardLeft, cond, nameof(ToolCondition.Left), info: Locale.ToolGuardInfo);
        AddText(FieldsHost, Locale.ToolGuardRight, cond, nameof(ToolCondition.Right), info: Locale.ToolGuardInfo);
    }

    private static void AddText(StackPanel host, string label, object source, string prop, bool browse = false, string? info = null)
    {
        var title = host.Add<Label>(l =>
        {
            l.Content = label;
            l.FontSize = 13;
            l.Padding = new Thickness(0);
            l.Margin = new Thickness(2, 6, 0, 2);
            l.Foreground = PowerAimUIExtensions.LookupBrush("FluentTextPrimary", Colors.White);
        });
        if (info != null) title.WithInfo(info);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tb = new TextBox
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 5, 6, 5),
            Background = Brushes.Transparent,
            BorderBrush = PowerAimUIExtensions.LookupBrush("FluentStroke", Colors.Gray),
            Foreground = PowerAimUIExtensions.LookupBrush("FluentTextPrimary", Colors.White)
        };
        tb.SetBinding(TextBox.TextProperty, new Binding(prop)
        {
            Source = source,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });
        Grid.SetColumn(tb, 0);
        row.Children.Add(tb);

        if (browse)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var b = new APButton("…") { Margin = new Thickness(6, 0, 0, 0), MinWidth = 40 };
            b.Reader.Click += (_, _) =>
            {
                var dlg = new OpenFileDialog { CheckFileExists = true };
                if (dlg.ShowDialog() == true && source is RunExeAction r) r.Path = dlg.FileName;
            };
            Grid.SetColumn(b, 1);
            row.Children.Add(b);
        }

        host.Children.Add(row);
    }

    private static void AddBool(StackPanel host, string label, object source, string prop, string? info = null)
    {
        var tgl = new AToggle
        {
            Text = label,
            BorderBrush = Brushes.Transparent,
            Background = Brushes.Transparent,
            Margin = new Thickness(0, 8, 0, 0)
        };
        tgl.SetBinding(AToggle.CheckedProperty, new Binding(prop)
        {
            Source = source,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged
        });
        if (info != null) tgl.WithInfo(info);
        host.Children.Add(tgl);
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        _action.CancelEdit();
        DialogResult = false;
        Close();
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        _action.EndEdit();
        DialogResult = true;
        Close();
    }

    private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
}
