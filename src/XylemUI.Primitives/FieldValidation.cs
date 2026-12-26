namespace XylemUI.Primitives;

/// <summary>
/// The validation of a field's value, whatever the value's type (design §13.1, "文字の入力の組", "検証の手助け"): the field and the
/// form hold it as this type. An app makes a <see cref="FieldValidation{T}"/> and gives it to one field with
/// <see cref="FieldOptions.Validation"/>.
/// </summary>
public abstract class FieldValidation
{
    private readonly Signal<string?> _error = Signal.Create<string?>(null);

    // The tree whose field holds it, for a hot reload's rebuild (HotReloadKeys.TreeNumber).
    private int _heldIn;

    // The field of the tree before, while a rebuild's new field holds it: a rebuild that fails disposes the new field, and the old
    // one, which stays, holds it again (design §2.13, "作り直しで例外が出た時").
    private FieldEntry? _before;
    private int _beforeHeldIn;

    /// <summary>
    /// Initializes a new instance of the <see cref="FieldValidation"/> class.
    /// </summary>
    /// <param name="timing">When the validation runs by itself; <see langword="null"/> takes the form's.</param>
    private protected FieldValidation(ValidationTiming? timing) => Timing = timing;

    /// <summary>
    /// Gets the error the last validation found, <see langword="null"/> for none: the rule's, or the error of an empty value of a field
    /// that needs one (design §13.1, "必須"). <see cref="Reset"/> and <see cref="FormState.ClearErrors"/> take it away.
    /// </summary>
    public IReadOnlySignal<string?> Error => _error;

    /// <summary>
    /// Gets when the validation runs by itself; <see langword="null"/> takes the form's, or <see cref="ValidationTiming.OnSubmit"/>
    /// outside a form.
    /// </summary>
    internal ValidationTiming? Timing { get; }

    /// <summary>
    /// Gets the field the validation is given to; <see langword="null"/> for none.
    /// </summary>
    internal FieldEntry? Field { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the validation runs again at each change of the value: after a validation that found an
    /// error, or after the focus left the field (design §13.1, "いつ見せるか").
    /// </summary>
    internal bool Touched { get; set; }

    /// <summary>
    /// Runs the validation now: an empty value of a field that needs one is an error without the rule; else the rule's result is.
    /// </summary>
    /// <returns><see langword="true"/> when the validation found no error and the field shows no error of a part.</returns>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public bool Validate()
    {
        // Checked before Run, which writes the reactive runtime's static of the running computation: a read of the value's
        // signal would throw only after that write.
        UiThread.VerifyAccess();
        return Run();
    }

    /// <summary>
    /// Writes the value the validation was made with back to the value's signal, and takes away the error and the state that runs the
    /// validation at each change (design §13.1, "`Reset` と `ClearErrors`").
    /// </summary>
    /// <exception cref="InvalidOperationException">The calling thread is not the UI thread.</exception>
    [UiThreadOnly]
    public void Reset()
    {
        UiThread.VerifyAccess();
        WriteInitial();
        ClearErrors();
    }

    /// <summary>
    /// Runs the validation, its rule untracked by the effect that calls it, and records the error.
    /// </summary>
    /// <returns><see langword="true"/> when it found no error and the field shows no error of a part.</returns>
    internal bool Run()
    {
        Computation? running = ReactiveRuntime.Current;
        ReactiveRuntime.Current = null;
        string? error;
        try
        {
            error = Check(Field?.RequiredError());
        }
        finally
        {
            ReactiveRuntime.Current = running;
        }

        _error.Set(error);
        if (error is not null)
        {
            Touched = true;
        }

        return error is null && Field?.HasProblem() != true;
    }

    /// <summary>
    /// Takes away the error and the state that runs the validation at each change, the value kept.
    /// </summary>
    internal void ClearErrors()
    {
        _error.Set(null);
        Touched = false;
        ForgetChecked();
    }

    /// <summary>
    /// Gives the validation to a field.
    /// </summary>
    /// <param name="field">The field.</param>
    /// <exception cref="InvalidOperationException">Another field holds it: a field of the same tree, or of the tree before when no
    /// hot reload's rebuild runs (design §2.13, "窓の外でアプリが持つ物").</exception>
    internal void Bind(FieldEntry field)
    {
        if (Field is not null)
        {
            if (!HotReloadKeys.TakesOver(_heldIn))
            {
                throw new InvalidOperationException("A FieldValidation is given to one field only; make one for each field.");
            }

            _before = Field;
            _beforeHeldIn = _heldIn;
        }

        Field = field;
        _heldIn = HotReloadKeys.TreeNumber;
    }

    /// <summary>
    /// Takes the validation from the field that holds it, when the field is disposed. When a rebuild's new field goes and the field
    /// of the tree before stays, that field holds it again.
    /// </summary>
    /// <param name="field">The field.</param>
    internal void Unbind(FieldEntry field)
    {
        if (ReferenceEquals(Field, field))
        {
            Field = _before;
            _heldIn = _beforeHeldIn;
            _before = null;
        }
        else if (ReferenceEquals(_before, field))
        {
            _before = null;
        }
    }

    /// <summary>
    /// Makes the effect that calls <paramref name="changed"/> at each change of the value after the first run, in the current scope.
    /// A change that <see cref="Reset"/> wrote calls nothing, and nor does a change to the value the last validation checked, as when a
    /// part writes the value it read and the field's validation runs in the same batch (design §13.1, "フォーカスが離れた時と Enter
    /// の順").
    /// </summary>
    /// <param name="changed">What runs at a change.</param>
    internal abstract void Watch(Action changed);

    /// <summary>
    /// Returns the error of the value now.
    /// </summary>
    /// <param name="requiredError">The error of an empty value when the field needs a value; <see langword="null"/> when it does not.</param>
    /// <returns>The error, or <see langword="null"/> for none.</returns>
    private protected abstract string? Check(string? requiredError);

    /// <summary>
    /// Forgets the value the last validation checked, so that the next change runs the validation whatever the value.
    /// </summary>
    private protected abstract void ForgetChecked();

    /// <summary>
    /// Writes the value the validation was made with.
    /// </summary>
    private protected abstract void WriteInitial();
}

/// <summary>
/// The validation of a field's value that an app makes (design §13.1, "文字の入力の組", "検証の手助け"): the value's signal, the rule,
/// and when the validation runs by itself. Given to a field with <see cref="FieldOptions.Validation"/>, it registers with the
/// nearest <see cref="Primitive.Form"/>, and the field shows its <see cref="FieldValidation.Error"/>.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
public sealed class FieldValidation<T> : FieldValidation
{
    private readonly Signal<T> _value;
    private readonly Func<T, string?> _rule;
    private readonly T _initial;
    private bool _resetWrite;

    // The value the last validation checked, while the error it found is the one shown.
    private T _checked = default!;
    private bool _hasChecked;

    /// <summary>
    /// Initializes a new instance of the <see cref="FieldValidation{T}"/> class, which keeps the value now for
    /// <see cref="FieldValidation.Reset"/>.
    /// </summary>
    /// <param name="value">The signal of the value.</param>
    /// <param name="rule">The rule: returns the error of a value, or <see langword="null"/> when the value passes. It is called on the UI
    /// thread, and the signals it reads do not run it again. A change to the value the last validation checked does not call it again,
    /// until <see cref="FieldValidation.Reset"/> or <see cref="FormState.ClearErrors"/>.</param>
    /// <param name="timing">When the validation runs by itself; <see langword="null"/> takes the form's, or
    /// <see cref="ValidationTiming.OnSubmit"/> outside a form.</param>
    public FieldValidation(Signal<T> value, Func<T, string?> rule, ValidationTiming? timing = null)
        : base(timing)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(rule);
        _value = value;
        _rule = rule;
        _initial = value.Peek();
    }

    /// <inheritdoc/>
    internal override void Watch(Action changed)
    {
        _resetWrite = false;
        bool first = true;
        _ = Effect.Create(() =>
        {
            _ = _value.Get();
            if (first)
            {
                first = false;
                return;
            }

            // A reset's own write runs nothing; another write in the same batch, which leaves another value, still does.
            T now = _value.Peek();
            bool reset = _resetWrite;
            _resetWrite = false;
            if (reset && EqualityComparer<T>.Default.Equals(now, _initial))
            {
                return;
            }

            // A value the last validation checked runs nothing: a part that reads its text writes the value, and the field's
            // validation then runs in the same batch, as the focus leaves or on Enter, so that the rule runs once (design §13.1,
            // "フォーカスが離れた時と Enter の順"; Issue #1280).
            if (_hasChecked && EqualityComparer<T>.Default.Equals(now, _checked))
            {
                return;
            }

            changed();
        });
    }

    /// <inheritdoc/>
    private protected override string? Check(string? requiredError)
    {
        T value = _value.Peek();
        _checked = value;
        _hasChecked = true;

        // Empty is null or a string of length 0; a string of spaces is the rule's to judge (design §13.1, "必須", PR #1212's question 8).
        return requiredError is not null && (value is null || value is string { Length: 0 }) ? requiredError : _rule(value);
    }

    /// <inheritdoc/>
    private protected override void ForgetChecked()
    {
        _checked = default!;
        _hasChecked = false;
    }

    /// <inheritdoc/>
    private protected override void WriteInitial()
    {
        if (!EqualityComparer<T>.Default.Equals(_value.Peek(), _initial))
        {
            _resetWrite = true;
            _value.Set(_initial);
        }
    }
}
