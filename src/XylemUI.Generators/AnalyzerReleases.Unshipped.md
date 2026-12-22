; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
XYLEM001 | XylemUI | Error | A type with [Action] does not implement IAction
XYLEM002 | XylemUI | Error | An action has no constructor without parameters
XYLEM003 | XylemUI | Error | Two actions have one name
XYLEM004 | XylemUI | Error | An action's name is empty
XYLEM005 | XylemUI | Error | An action's type cannot be named from the table
XYLEM006 | XylemUI | Warning | An action's property cannot be given by name
XYLEM007 | XylemUI | Error | The class of the default key bindings has no AddDefaults method
XYLEM008 | XylemUI | Error | The app references more than one platform host
XYLEM009 | XylemUI | Error | The class of the platform host has no Register method
XYLEM010 | XylemUI | Error | The app has more than one window theme
XYLEM011 | XylemUI | Error | The class of the window theme has no Wrap method
XYLEM012 | XylemUI | Error | An ARB file of a message dictionary cannot be read
XYLEM013 | XylemUI | Error | An ARB file has no locale or a wrong one
XYLEM014 | XylemUI | Error | A message dictionary has two ARB files of one locale
XYLEM015 | XylemUI | Error | The ARB file of a region or a script has no file of its language
XYLEM016 | XylemUI | Error | The attribute of a message dictionary is wrong
XYLEM017 | XylemUI | Error | A message's key makes no member
XYLEM018 | XylemUI | Error | A message's text breaks the syntax
XYLEM019 | XylemUI | Error | A message has an argument type the generator does not read
XYLEM020 | XylemUI | Error | A placeholder's type cannot be used
XYLEM021 | XylemUI | Error | A translation's placeholders differ from the template's
XYLEM022 | XylemUI | Error | A placeholder's format cannot be written
XYLEM023 | XylemUI | Warning | A plural category is not one the locale's rules select
XYLEM024 | XylemUI | Warning | A plural category the locale's rules select is missing
XYLEM025 | XylemUI | Warning | A translation has a message the template does not have
XYLEM026 | XylemUI | Warning | A locale does not translate a message
XYLEM027 | XylemUI | Warning | An ARB file's locale is not one of CLDR's
XYLEM028 | XylemUI | Error | The attribute of the translations of a message dictionary is wrong
XYLEM029 | XylemUI | Error | A locale an app declares is not a well-formed tag
XYLEM030 | XylemUI | Error | Two assemblies give a message dictionary one locale
XYLEM031 | XylemUI | Error | An element placeholder is not written once at a message's top level
XYLEM032 | XylemUI | Warning | A translation lists untranslated keys that are found from the files
XYLEM033 | XylemUI | Error | An action's attribute gives one of TitleMessages and Title without the other
XYLEM034 | XylemUI | Error | An action's TitleMessages is no message dictionary
XYLEM035 | XylemUI | Error | An action's Title is no message of the dictionary without parameters
XYLEM036 | XylemUI | Error | An action's TitleMessages names none or several of the dictionaries of its simple name
