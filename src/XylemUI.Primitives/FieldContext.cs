namespace XylemUI.Primitives;

/// <summary>
/// What a field gives the parts made inside its control (design §13.1, "文字の入力の組", "`Field` が関係を付けるノード"): a part reads
/// <see cref="Current"/> while it is made, passes the node that takes its focus, reads whether the field needs a value, and reports
/// the errors it finds itself.
/// </summary>
public sealed class FieldContext
{
    private readonly bool _required;
    private readonly Signal<bool> _showsError = Signal.Create(false);
    private List<IReadOnlySignal<string?>>? _problems;
    private Element _target;
    private bool _built;

    /// <summary>
    /// Initializes a new instance of the <see cref="FieldContext"/> class.
    /// </summary>
    /// <param name="required">Whether the field needs a value.</param>
    internal FieldContext(bool required) => _required = required;

    /// <summary>
    /// Gets the key of the nearest field around the code that runs, which a part reads while it is made: <see langword="null"/>
    /// outside a field's control.
    /// </summary>
    public static Context<FieldContext?> Current { get; } = new(null);

    /// <summary>
    /// Gets a value indicating whether the field needs a value (<see cref="FieldOptions.Required"/>): a part that checks for an empty
    /// value itself reads it with its own option of the same name, either of which makes it check (design §13.1, "必須").
    /// </summary>
    public bool Required => _required;

    /// <summary>
    /// Gets whether the message the field shows is an error, which a theme's look of the control reads (design §13.1, "テーマ");
    /// <see langword="false"/> until the field is made.
    /// </summary>
    internal IReadOnlySignal<bool> ShowsError => _showsError;

    /// <summary>
    /// Gets the node a part attached, or none.
    /// </summary>
    internal Element Target => _target;

    /// <summary>
    /// Gets the errors the parts reported, in the order they were reported; <see langword="null"/> for none.
    /// </summary>
    internal List<IReadOnlySignal<string?>>? Problems => _problems;

    /// <summary>
    /// Gets or sets the field's label, or none: a token field names its row of chips with its text (design §13.1, "チップのキーと a11y").
    /// </summary>
    internal Element Label { get; set; }

    /// <summary>
    /// Gets or sets what the field does when a field of one line inside it sends its text.
    /// </summary>
    internal Action? OnSubmitted { get; set; }

    /// <summary>
    /// Passes the node that takes the part's focus, to which the field gives its relations and states (labelled-by, described-by,
    /// error-message, Invalid, Required) in place of the control. A part calls it once, while it is made.
    /// </summary>
    /// <param name="focusTarget">The node.</param>
    /// <exception cref="ArgumentException"><paramref name="focusTarget"/> is no node.</exception>
    /// <exception cref="InvalidOperationException">A part attached a node to the field already, or the field is made already, or
    /// the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Attach(Element focusTarget)
    {
        UiThread.VerifyAccess();
        if (focusTarget.IsNone)
        {
            throw new ArgumentException("The node attached to a field is a node.", nameof(focusTarget));
        }

        VerifyBuilding();
        if (!_target.IsNone)
        {
            throw new InvalidOperationException("One part attaches one node to a field; a node is attached to this field already.");
        }

        _target = focusTarget;
    }

    /// <summary>
    /// Passes the signal of an error the part finds itself (a number it cannot read, a value out of its range), <see langword="null"/>
    /// while there is none. While one is not <see langword="null"/>, the field shows it before the validation's error; of several, the
    /// first reported (design §13.1, "見せる誤りの選び方"). A part calls it while it is made.
    /// </summary>
    /// <param name="problem">The signal of the error.</param>
    /// <exception cref="InvalidOperationException">The field is made already, or the calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void ReportProblem(IReadOnlySignal<string?> problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        UiThread.VerifyAccess();
        VerifyBuilding();
        (_problems ??= []).Add(problem);
    }

    /// <summary>
    /// Writes whether the message the field shows is an error.
    /// </summary>
    /// <param name="error">Whether it is.</param>
    internal void ShowError(bool error) => _showsError.Set(error);

    /// <summary>
    /// Tells the field that a field of one line inside it sends its text with Enter, before the field's own handler runs.
    /// </summary>
    internal void Submitted() => OnSubmitted?.Invoke();

    /// <summary>
    /// Gets a value indicating whether a part can attach its node now: the field is being made and no part attached one.
    /// </summary>
    internal bool CanAttach => !_built && _target.IsNone;

    /// <summary>
    /// Marks the field made: a part made later attaches no node and reports no error to it.
    /// </summary>
    internal void Built() => _built = true;

    private void VerifyBuilding()
    {
        if (_built)
        {
            throw new InvalidOperationException("A part attaches its node to a field and reports its errors while the field's control is made.");
        }
    }
}
