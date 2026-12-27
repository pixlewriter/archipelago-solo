def table(text):
    """"name | what it does" on each line, as a dictionary."""
    return {name.strip(): what.strip() for name, _, what in (line.partition(" | ") for line in text.strip().splitlines() if line.strip())}
