namespace AStarDev.FunctionalParadigm;

/// <summary>Operators on <see cref="Option{T}" /> of a value type, kept apart from <see cref="OptionExtensions" /> because C# cannot overload a member on its constraint alone.</summary>
public static class OptionValueExtensions
{
    extension<T>(Option<T> option) where T : struct
    {
        /// <summary>Converts back to a nullable value type, for the one place an absent value has to leave the application as <c>null</c>: a public API, a wire field or a record that cannot reference this library.</summary>
        /// <returns>The value for a <see cref="Some{T}" />, <c>null</c> for a <see cref="None{T}" />.</returns>
        /// <example>
        /// <code>
        /// int? retries = Option.Some(3).ToNullable();
        /// </code>
        /// </example>
        public T? ToNullable() => option.Value is Some<T> some ? some.Value : null;
    }
}
