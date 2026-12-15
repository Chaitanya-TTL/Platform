import os
from urllib.parse import urlsplit


def _unquote(value: str) -> str:
    if len(value) >= 2 and value[0] == value[-1] and value[0] in {"'", '"'}:
        return value[1:-1]
    return value


def normalize_windchill_origin(hostname: str) -> str:
    value = _unquote(hostname).strip().rstrip("/")
    if not value:
        return ""
    candidate = value if "://" in value else f"http://{value}"
    parsed = urlsplit(candidate)
    if parsed.scheme not in {"http", "https"} or not parsed.hostname or parsed.path not in {"", "/"} or parsed.query or parsed.fragment:
        raise ValueError("WINDCHILL_HOSTNAME must be a hostname or HTTP(S) origin.")
    return f"{parsed.scheme}://{parsed.netloc}"


def _environment_bool(name: str, default: bool) -> bool:
    value = os.getenv(name)
    if value is None:
        return default
    normalized = _unquote(value).strip().lower()
    if normalized in {"1", "true", "yes", "on"}:
        return True
    if normalized in {"0", "false", "no", "off"}:
        return False
    raise ValueError(f"{name} must be set to true or false.")


HOSTNAME = _unquote(os.getenv("WINDCHILL_HOSTNAME", "")).strip().rstrip("/")
WINDCHILL_ORIGIN = normalize_windchill_origin(HOSTNAME)
USERNAME = _unquote(os.getenv("WINDCHILL_USERNAME", "")).strip()
PASSWORD = _unquote(os.getenv("WINDCHILL_PASSWORD", ""))
VERIFY_SSL = _environment_bool("WINDCHILL_VERIFY_SSL", False)
DEFAULT_PART_ID = '572081'
DEFAULT_PRODUCT_NAME = 'Bike'
DEFAULT_OUTPUT = 'windchill_extraction.json'
