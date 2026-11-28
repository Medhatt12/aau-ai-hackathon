from __future__ import annotations

import sys
from pathlib import Path

# The bridge is a flat script folder (not an installed package): make bridge_core importable.
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
