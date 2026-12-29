# Code Guidelines

These rules bind all code you write or change, tests included. Parts of the codebase predate them: where neighbouring code differs, follow this file, and bring every method, class and component you change into line.

The builds check part of this file: the backend's `var`, line length and comments on public code, and the frontend's Rules of React. Before finishing, check each changed class, method and component against the rest.

## Documentation comments

Every class, record, interface, enum, method, component, hook and function declaration has a complete documentation comment, whether public or private, and so does every public property. Anonymous callbacks are exempt. C# allows no XML comment on a local function: use `//` there.

Complete means:

- A summary that says what the caller cannot read from the name and signature: purpose, units, ordering, what null means, side effects.
- Every parameter and type parameter.
- The return value, unless there is none.
- Every exception thrown on purpose.
- Full sentences, ending with a full stop.

When you change behaviour, update the comment in the same edit.

### C#: XML documentation

Use `<summary>`, `<param>`, `<typeparam>`, `<returns>` and `<exception cref="...">`. Put background in `<remarks>`. Refer to code with `<see cref="..."/>` and `<paramref name="..."/>`. Primary constructor parameters are documented with `<param>` on the type. Overrides and interface implementations use `<inheritdoc/>` unless they add behaviour.

```csharp
/// <summary>Adds up the amounts of each month.</summary>
/// <param name="amounts">Pairs of a month from 1 to 12 and an amount in euros.</param>
/// <returns>Twelve sums from January to December, zero for a month without amounts.</returns>
private static decimal[] ByMonth(IEnumerable<(int Month, decimal Amount)> amounts)
```

### TypeScript: TSDoc

Use `@param name - ...`, `@typeParam`, `@returns` and `@throws`; the types stay in the signature. For a component, describe what it shows and when it shows nothing, and document destructured props as `@param props`. Props that need explanation get a comment on their field in the props type.

```tsx
/**
 * One table row with the amounts of all months and their total.
 *
 * @param props - The row's label and figures, and how to emphasise it.
 * @returns The table row, with a dash for each amount of zero.
 */
function FigureRow({ name, row, sub, bold }: FigureRowProps) {
```

## C#

Follow Microsoft's [coding conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions) and [identifier names](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/identifier-names). The rules most easily missed:

- `var` only where the right-hand side shows the type (`new`, a cast) or the type is anonymous. Otherwise write the type, also for `foreach` variables and for built-in types such as `int` and `string`.
- Private fields are `_camelCase`, private static fields `s_camelCase`, constants `PascalCase`.
- Names are whole words. Single letters are for loop counters only.
- Catch specific exceptions that you can handle.
- Comments stand on their own line, start with a capital and end with a full stop.

Two deviations: lines may be up to 120 characters, since Microsoft's limit of 65 is for its documentation pages. Test methods are named as sentences, `Like_this_one`.

## React

Follow the [Rules of React](https://react.dev/reference/rules). `npm run lint` finds many violations, but not all:

- Rendering is pure: the same props, state and context give the same output. Side effects belong in event handlers, or in effects if no event causes them.
- Props, state and anything already passed to JSX are immutable: create new objects and arrays.
- Hooks are called at the top level of a component or custom hook, before any early return.
- List keys are stable ids from the data. Where there are none and the list never changes, silence the linter for that line and say why.

### useEffect

An effect synchronises a component with an **external system**: the network, a browser API, a timer, a non-React widget. Name that system before writing one. If there is none, use the alternative:

| Goal | Use |
| --- | --- |
| Derive a value from props or state | Calculate it during rendering |
| Cache an expensive calculation | `useMemo` |
| React to a click, input or submit | The event handler |
| Share logic between handlers | A function that each handler calls |
| Reset all state when a prop changes | A different `key` on the component |
| Adjust some state when a prop changes | Store less, such as an id, and derive the rest during rendering |
| Change several states in sequence | One event handler that calculates them all |
| Tell the parent about a change | Call the parent's callback in the same handler, or lift the state up |
| Give the parent data that a child fetched | Fetch in the parent and pass the data down |
| Read an external store | `useSyncExternalStore` |
| Run something once per app load | Module-level code, outside components |

```tsx
// Redundant state and an extra render:
const [total, setTotal] = useState(0)
useEffect(() => setTotal(sum(amounts)), [amounts])

// Instead:
const total = sum(amounts)
```

Where an effect is right:

- List every reactive value it reads as a dependency. To drop a dependency, change the code so that it no longer reads the value.
- Return a cleanup that undoes the setup: unsubscribe, clear the timer, close the connection. Strict Mode runs setup, cleanup and setup again in development, and the effect must survive that.
- When fetching, ignore outdated answers in the cleanup, as `MonthlyReportPage` does with `outdated`. Put a fetch that several components need in a custom hook, such as `useOverview`.
- Give each effect one purpose.

More cases and examples: [You Might Not Need an Effect](https://react.dev/learn/you-might-not-need-an-effect).
