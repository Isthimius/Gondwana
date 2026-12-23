"""Present C# records with bodies to Doxygen 1.14 as explicit types and constructors."""
from pathlib import Path
import re
import sys


# Only the simple declarations in FILTER_PATTERNS are supported. Leave records
# without bodies alone. Keep line numbers intact for links to unfiltered source.
RECORD = re.compile(
    r'^(public (?:sealed |readonly )?)record (struct )?(\w+)(\([^(){};]*\))?(\s*)\{',
    re.MULTILINE)


def expand(match):
    modifiers, kind, name, parameters, whitespace = match.groups()
    declaration = f"{modifiers}{kind or 'class '}{name}"
    if not parameters:
        return declaration + whitespace + '{'
    return f'{declaration} {{ public {name}{parameters};' + whitespace


if __name__ == '__main__':
    source = Path(sys.argv[1]).read_text(encoding='utf-8')
    sys.stdout.buffer.write(RECORD.sub(expand, source).encode('utf-8'))
