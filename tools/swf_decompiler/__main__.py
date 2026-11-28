"""Module runner for ``python -m swf_decompiler``."""

import sys
from .cli import main

if __name__ == "__main__":
    sys.exit(main())
