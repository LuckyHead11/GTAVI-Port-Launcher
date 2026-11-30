"""The one-time "leave a star" ask, and where it goes."""

URL = "https://github.com/LuckyHead11/ViceLauncher"

# A run that lasted this long counts as the program having done its job.
ENOUGH_SECONDS = 600


def due(ran_seconds: float, asked: bool) -> bool:
    """Asked once, and only after a real session, never on a first look at the window."""
    return not asked and ran_seconds >= ENOUGH_SECONDS
