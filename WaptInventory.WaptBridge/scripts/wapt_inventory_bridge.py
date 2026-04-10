#!/usr/bin/env python3

from __future__ import annotations

import argparse
import base64
from concurrent.futures import ThreadPoolExecutor, as_completed
from dataclasses import dataclass
from datetime import datetime, timezone
from enum import IntEnum
import json
import os
import signal
import socket
import ssl
import subprocess
import sys
import tempfile
from typing import Any, Dict, Iterable, List, Optional, Sequence, Tuple
from urllib.error import HTTPError, URLError
from urllib.parse import urlencode, urljoin
from urllib.request import HTTPSHandler, OpenerDirector, Request, build_opener

try:
    from cryptography.hazmat.primitives import serialization
    from cryptography.hazmat.primitives.serialization import pkcs12
except ImportError:
    serialization = None
    pkcs12 = None


CONTRACT_VERSION = "1.0"
DEFAULT_TIMEOUT_SECONDS = 90.0
DEFAULT_HOST_PAGE_SIZE = 500
DEFAULT_MAX_WORKERS = 8
MAX_NATIVE_WAPT_SERVER_REQUEST_WORKERS = 2
HOST_COLUMNS = [
    "uuid",
    "computer_fqdn",
    "computer_name",
    "last_seen_on",
    "computer_ad_site",
    "computer_ad_ou",
    "computer_ad_groups",
    "host_info",
    "host_capabilities",
]
EXCLUDED_INSTALL_STATUSES = {"MISSING", "NEED-INSTALL", "TO-INSTALL"}


class ExitCode(IntEnum):
    SUCCESS = 0
    INVALID_CONFIGURATION = 2
    NETWORK_FAILURE = 3
    API_FAILURE = 4
    INVALID_RESPONSE = 5
    UNEXPECTED_FAILURE = 10


class BridgeError(Exception):
    def __init__(self, exit_code: ExitCode, message: str) -> None:
        super().__init__(message)
        self.exit_code = exit_code
        self.message = message


@dataclass(frozen=True)
class BridgeConfig:
    server_url: Optional[str]
    client_pkcs12_path: Optional[str]
    client_pkcs12_password: Optional[str]
    client_pkcs12_password_source: Optional[str]
    client_cert_path: Optional[str]
    client_key_path: Optional[str]
    client_key_password: Optional[str]
    server_ca_cert_path: Optional[str]
    verify_ssl: bool
    timeout_seconds: float
    dry_run: bool
    configuration_test: bool
    recent_first: bool
    host_limit: Optional[int]
    max_workers: int
    package_prefix: Optional[str]
    machines_only: bool
    skip_repository_catalog: bool
    username: Optional[str]
    password_env_name: Optional[str]
    authentication_mode: Optional[str]
    wapt_config_path: Optional[str]
    wapt_runtime_dir: Optional[str]


class WaptApiClient:
    def __init__(self, config: BridgeConfig) -> None:
        self._base_url = normalize_server_url(config.server_url)
        self._timeout_seconds = config.timeout_seconds
        self._authorization_header = build_authorization_header(config)
        self._opener = build_http_opener(config)

    def get_result(
        self,
        path: str,
        query: Optional[Dict[str, Any]] = None,
        allow_error_codes: Optional[Iterable[str]] = None,
    ) -> Any:
        payload = self.request_json(path, query)
        if not isinstance(payload, dict):
            return payload

        if "success" not in payload and "result" not in payload and "msg" not in payload:
            return payload

        success = payload.get("success", True)
        if success:
            return payload.get("result")

        error_code = coerce_text(payload.get("error_code"))
        allowed_error_codes = set(allow_error_codes or [])
        if error_code in allowed_error_codes:
            return payload.get("result")

        message = coerce_text(payload.get("msg")) or "WAPT API returned success=false."
        if error_code:
            message = "%s (error_code=%s)" % (message, error_code)

        raise BridgeError(ExitCode.API_FAILURE, message)

    def request_json(self, path: str, query: Optional[Dict[str, Any]] = None) -> Any:
        request_url = build_request_url(self._base_url, path, query)
        headers = {
            "Accept": "application/json",
            "User-Agent": "WaptInventoryBridge/1.0",
        }

        if self._authorization_header:
            headers["Authorization"] = self._authorization_header

        request = Request(request_url, headers=headers, method="GET")

        try:
            with self._opener.open(request, timeout=self._timeout_seconds) as response:
                content_type = response.headers.get_content_charset() or "utf-8"
                body = response.read().decode(content_type, errors="replace")
        except HTTPError as exception:
            response_body = exception.read().decode("utf-8", errors="replace")
            if exception.code in (401, 403):
                raise BridgeError(
                    ExitCode.API_FAILURE,
                    "WAPT API authentication failed for %s (HTTP %s)." % (request_url, exception.code),
                ) from exception

            message = "WAPT API request failed for %s (HTTP %s)." % (request_url, exception.code)
            if response_body:
                message = "%s %s" % (message, response_body[:300].strip())
            raise BridgeError(ExitCode.API_FAILURE, message) from exception
        except (TimeoutError, socket.timeout) as exception:
            raise BridgeError(
                ExitCode.NETWORK_FAILURE,
                "The WAPT API request to %s timed out after %.1f second(s)." % (request_url, self._timeout_seconds),
            ) from exception
        except URLError as exception:
            reason = getattr(exception, "reason", exception)
            raise BridgeError(
                ExitCode.NETWORK_FAILURE,
                "Unable to reach the WAPT server at %s: %s" % (request_url, reason),
            ) from exception
        except OSError as exception:
            raise BridgeError(
                ExitCode.NETWORK_FAILURE,
                "Network failure while contacting %s: %s" % (request_url, exception),
            ) from exception

        try:
            return json.loads(body)
        except json.JSONDecodeError as exception:
            raise BridgeError(
                ExitCode.INVALID_RESPONSE,
                "The WAPT API response from %s is not valid JSON: %s" % (request_url, exception),
            ) from exception


class LocalWaptApiClient:
    def __init__(self, config: BridgeConfig) -> None:
        self._config = config
        self._timeout_seconds = config.timeout_seconds
        self._temporary_material_directory = None
        self._native_wapt_executable_path = resolve_local_wapt_native_executable_path(config)
        self._base_url = resolve_local_wapt_server_url(config)

        if self._native_wapt_executable_path:
            self._wapt = None
            self._server = None
            return

        common_module = load_local_wapt_common_module(config)

        try:
            self._wapt = common_module.Wapt(
                config_filename=config.wapt_config_path,
                disable_update_server_status=True,
            )
        except Exception as exception:
            raise BridgeError(
                ExitCode.INVALID_CONFIGURATION,
                "Unable to load the local WAPT configuration file %s: %s" % (config.wapt_config_path, exception),
            ) from exception

        self._base_url, self._server, self._temporary_material_directory = initialize_local_wapt_session(self._wapt, config)

    @property
    def uses_native_server_request(self) -> bool:
        return self._native_wapt_executable_path is not None

    def close(self) -> None:
        cleanup_temporary_directory(self._temporary_material_directory)
        self._temporary_material_directory = None

    def get_result(
        self,
        path: str,
        query: Optional[Dict[str, Any]] = None,
        allow_error_codes: Optional[Iterable[str]] = None,
    ) -> Any:
        payload = self.request_json(path, query)
        if not isinstance(payload, dict):
            return payload

        if "success" not in payload and "result" not in payload and "msg" not in payload:
            return payload

        success = payload.get("success", True)
        if success:
            return payload.get("result")

        error_code = coerce_text(payload.get("error_code"))
        allowed_error_codes = set(allow_error_codes or [])
        if error_code in allowed_error_codes:
            return payload.get("result")

        message = coerce_text(payload.get("msg")) or "Local WAPT request returned success=false."
        if error_code:
            message = "%s (error_code=%s)" % (message, error_code)

        raise BridgeError(ExitCode.API_FAILURE, message)

    def request_json(self, path: str, query: Optional[Dict[str, Any]] = None) -> Any:
        if self._native_wapt_executable_path:
            return execute_native_wapt_server_request(
                self._config,
                self._native_wapt_executable_path,
                self._base_url,
                path,
                query,
                self._timeout_seconds,
            )

        base_url = self._base_url
        if not base_url:
            raise BridgeError(
                ExitCode.INVALID_CONFIGURATION,
                "The local WAPT server URL could not be resolved from the current configuration.",
            )

        request_url = build_request_url(base_url, path, query)
        auth_credentials = build_local_wapt_admin_auth_credentials(self._config)

        try:
            response = execute_local_wapt_request(
                self._server,
                request_url,
                self._timeout_seconds,
                auth_credentials,
            )
        except Exception as exception:
            raise BridgeError(
                ExitCode.NETWORK_FAILURE,
                "The local WAPT session failed while contacting %s: %s" % (request_url, exception),
            ) from exception

        body = coerce_response_text(response)
        status_code = getattr(response, "status_code", None)

        if isinstance(status_code, int) and status_code >= 400:
            if status_code in (401, 403):
                raise BridgeError(
                    ExitCode.API_FAILURE,
                    build_local_wapt_admin_auth_error_message(request_url, status_code, auth_credentials),
                )

            if status_code == 400 and is_local_wapt_ssl_certificate_error(body):
                raise BridgeError(
                    ExitCode.API_FAILURE,
                    "The local WAPT client certificate was refused by the server at %s (HTTP %s). error_code=local_wapt_client_certificate_refused"
                    % (request_url, status_code),
                )

            message = "The local WAPT request failed for %s (HTTP %s)." % (request_url, status_code)
            if body:
                message = "%s %s" % (message, body[:300].strip())
            raise BridgeError(ExitCode.API_FAILURE, message)

        try:
            return json.loads(body)
        except json.JSONDecodeError as exception:
            raise BridgeError(
                ExitCode.INVALID_RESPONSE,
                "The local WAPT response from %s is not valid JSON: %s" % (request_url, exception),
            ) from exception

    def set_temporary_material_directory(self, path: Optional[str]) -> None:
        self._temporary_material_directory = path


def build_api_client(config: BridgeConfig) -> Any:
    if should_use_local_wapt_bridge(config):
        return LocalWaptApiClient(config)

    return WaptApiClient(config)


def should_use_local_wapt_bridge(config: BridgeConfig) -> bool:
    normalized_authentication_mode = normalize_authentication_mode(config.authentication_mode)
    return normalized_authentication_mode in {
        "automaticfromlocalwapt",
        "automatic",
        "localwapt",
        "local",
    }


def normalize_authentication_mode(value: Optional[str]) -> Optional[str]:
    text = coerce_text(value)
    return text.lower() if text else None


def resolve_local_wapt_server_url(config: BridgeConfig) -> Optional[str]:
    return try_normalize_server_url(
        first_non_empty(
            config.server_url,
            read_ini_value(config.wapt_config_path, "wapt_server", "server_url"),
        )
    )


def try_normalize_server_url(server_url: Optional[str]) -> Optional[str]:
    normalized_server_url = coerce_text(server_url)
    if not normalized_server_url:
        return None

    try:
        return normalize_server_url(normalized_server_url)
    except BridgeError:
        return None


def resolve_local_wapt_native_executable_path(config: BridgeConfig) -> Optional[str]:
    seen_paths = set()
    for candidate_path in iter_local_wapt_native_executable_candidates(config):
        normalized_candidate_path = coerce_text(candidate_path)
        if not normalized_candidate_path:
            continue

        normalized_lookup = os.path.normcase(os.path.normpath(normalized_candidate_path))
        if normalized_lookup in seen_paths:
            continue

        seen_paths.add(normalized_lookup)
        if os.path.isfile(normalized_candidate_path):
            return normalized_candidate_path

    return None


def iter_local_wapt_native_executable_candidates(config: BridgeConfig) -> Iterable[str]:
    runtime_directory = coerce_text(config.wapt_runtime_dir)
    if runtime_directory:
        yield from build_local_wapt_native_executable_candidates(runtime_directory)

    config_path = coerce_text(config.wapt_config_path)
    if config_path:
        yield from build_local_wapt_native_executable_candidates(os.path.dirname(config_path))

    for installation_directory in iter_local_wapt_runtime_candidates(config.wapt_runtime_dir):
        yield from build_local_wapt_native_executable_candidates(installation_directory)


def build_local_wapt_native_executable_candidates(directory_path: Optional[str]) -> Iterable[str]:
    normalized_directory_path = coerce_text(directory_path)
    if not normalized_directory_path:
        return

    yield os.path.join(normalized_directory_path, "wapt-get.exe")
    yield os.path.join(normalized_directory_path, "wapt-get.cmd")
    yield os.path.join(normalized_directory_path, "wapt-get.bat")


def load_local_wapt_common_module(config: BridgeConfig) -> Any:
    runtime_dir = config.wapt_runtime_dir
    if runtime_dir and runtime_dir not in sys.path:
        sys.path.insert(0, runtime_dir)

    try:
        import common  # type: ignore
    except Exception as exception:
        if runtime_dir:
            raise BridgeError(
                ExitCode.INVALID_CONFIGURATION,
                "Unable to load the local WAPT Python runtime from %s: %s" % (runtime_dir, exception),
            ) from exception

        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "Unable to load the local WAPT Python runtime. Configure the WAPT local installation or a compatible Python runtime that exposes common.py.",
        ) from exception

    return common


def initialize_local_wapt_session(wapt: Any, config: BridgeConfig) -> Tuple[str, Any, Optional[str]]:
    server = getattr(wapt, "waptserver", None)
    if server is None:
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "The local WAPT configuration file %s does not expose any WAPT server connection." % config.wapt_config_path,
        )

    if not config.verify_ssl:
        server.verify_cert = False

    configured_certificate_path = resolve_local_client_certificate_path(wapt, server, config)
    configured_private_key_path = resolve_local_client_private_key_path(wapt, server, config, configured_certificate_path)
    configured_private_key_password = resolve_local_client_private_key_password(config)

    temporary_material_directory = None
    if configured_certificate_path:
        extension = os.path.splitext(configured_certificate_path)[1].lower()
        if extension in {".p12", ".pfx"}:
            try:
                configured_certificate_path, configured_private_key_path, temporary_material_directory = materialize_pkcs12_client_certificate(
                    configured_certificate_path,
                    resolve_local_pkcs12_password(config),
                    resolve_local_pkcs12_password_source(config),
                )
            except BridgeError as exception:
                cleanup_temporary_directory(temporary_material_directory)
                raise BridgeError(
                    exception.exit_code,
                    adapt_local_pkcs12_error_message(exception.message),
                ) from exception
            configured_private_key_password = None

    if configured_certificate_path:
        server.client_certificate = configured_certificate_path
    if configured_private_key_path:
        server.client_private_key = configured_private_key_path
    if configured_private_key_password is not None:
        server.private_key_password_callback = lambda *args: configured_private_key_password

    try:
        server.get_requests_session()
    except Exception as exception:
        cleanup_temporary_directory(temporary_material_directory)
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            build_local_wapt_session_error_message(
                config,
                configured_certificate_path,
                configured_private_key_path,
                configured_private_key_password is not None,
                exception,
            ),
        ) from exception

    base_url = normalize_server_url(getattr(server, "server_url", None))
    return base_url, server, temporary_material_directory


def build_local_wapt_admin_auth_credentials(config: BridgeConfig) -> Optional[Tuple[str, str]]:
    username = coerce_text(config.username)
    password = secret_env(config.password_env_name)
    if username and password is not None:
        return username, password

    return None


def execute_local_wapt_request(
    server: Any,
    request_url: str,
    timeout_seconds: float,
    auth_credentials: Optional[Tuple[str, str]],
) -> Any:
    response = execute_local_wapt_session_request(server, request_url, timeout_seconds, True, None)
    if getattr(response, "status_code", None) == 401 and auth_credentials is not None:
        response = execute_local_wapt_session_request(server, request_url, timeout_seconds, True, auth_credentials)

    if getattr(response, "status_code", None) == 400:
        response = execute_local_wapt_session_request(server, request_url, timeout_seconds, False, None)
        if getattr(response, "status_code", None) == 401 and auth_credentials is not None:
            response = execute_local_wapt_session_request(server, request_url, timeout_seconds, False, auth_credentials)

    return response


def execute_local_wapt_session_request(
    server: Any,
    request_url: str,
    timeout_seconds: float,
    use_ssl_auth: bool,
    auth_credentials: Optional[Tuple[str, str]],
) -> Any:
    session = server.get_requests_session(use_ssl_auth=use_ssl_auth)
    return session.get(
        request_url,
        timeout=timeout_seconds,
        headers={
            "Accept": "application/json",
            "User-Agent": "WaptInventoryBridge/1.0",
        },
        auth=auth_credentials,
    )


def build_local_wapt_admin_auth_error_message(
    request_url: str,
    status_code: int,
    auth_credentials: Optional[Tuple[str, str]],
) -> str:
    if auth_credentials is None:
        return "The local WAPT server API requires additional admin credentials for %s (HTTP %s). error_code=local_wapt_admin_credentials_required" % (
            request_url,
            status_code,
        )

    return "The local WAPT admin credentials were rejected by the server for %s (HTTP %s). error_code=local_wapt_admin_credentials_invalid" % (
        request_url,
        status_code,
    )


def is_local_wapt_ssl_certificate_error(body: str) -> bool:
    lowered = body.lower()
    return "ssl certificate error" in lowered or ("certificate" in lowered and "ssl" in lowered)


def resolve_local_client_certificate_path(wapt: Any, server: Any, config: BridgeConfig) -> Optional[str]:
    configured_certificate_path = first_non_empty(
        getattr(wapt, "personal_certificate_path", None),
        getattr(server, "client_certificate", None),
        read_ini_value(config.wapt_config_path, "client_certificate"),
        read_ini_value(config.wapt_config_path, "personal_certificate_path", "personal_certificate"),
    )

    return configured_certificate_path if configured_certificate_path and os.path.isfile(configured_certificate_path) else None


def resolve_local_client_private_key_path(
    wapt: Any,
    server: Any,
    config: BridgeConfig,
    configured_certificate_path: Optional[str],
) -> Optional[str]:
    explicit_private_key_path = first_non_empty(
        getattr(server, "client_private_key", None),
        read_ini_value(config.wapt_config_path, "client_private_key", "private_key"),
    )

    if explicit_private_key_path and os.path.isfile(explicit_private_key_path):
        return explicit_private_key_path

    if not configured_certificate_path:
        return None

    extension = os.path.splitext(configured_certificate_path)[1].lower()
    if extension == ".pem":
        return configured_certificate_path if os.path.isfile(configured_certificate_path) else None

    if extension in {".crt", ".cer"}:
        companion_private_key_path = find_first_existing_path(
            os.path.splitext(configured_certificate_path)[0] + ".pem",
            os.path.splitext(configured_certificate_path)[0] + ".key",
        )
        if companion_private_key_path:
            return companion_private_key_path

    return None


def resolve_local_client_private_key_password(config: BridgeConfig) -> Optional[str]:
    local_secret_source_name = resolve_local_private_key_secret_source_name()
    if local_secret_source_name:
        return secret_env(local_secret_source_name)

    source_name = first_present_env_name(
        "WAPT_CLIENT_KEY_PASSWORD",
        "WAPTINVENTORY_WAPT_CLIENT_KEY_PASSWORD",
    )
    if source_name:
        return secret_env(source_name)

    return first_non_empty(
        read_ini_value(config.wapt_config_path, "private_key_password"),
        read_ini_value(config.wapt_config_path, "personal_certificate_password"),
    )


def resolve_local_pkcs12_password(config: BridgeConfig) -> Optional[str]:
    local_secret_source_name = resolve_local_private_key_secret_source_name()
    if local_secret_source_name:
        return secret_env(local_secret_source_name)

    return first_non_empty(
        secret_env(first_present_env_name(
            "WAPT_CLIENT_PKCS12_PASSWORD",
            "WAPTINVENTORY_WAPT_CLIENT_PKCS12_PASSWORD",
        )),
        read_ini_value(config.wapt_config_path, "personal_certificate_password", "private_key_password"),
    )


def resolve_local_pkcs12_password_source(config: BridgeConfig) -> Optional[str]:
    local_secret_source_name = resolve_local_private_key_secret_source_name()
    if local_secret_source_name:
        return local_secret_source_name

    return first_present_env_name(
        "WAPT_CLIENT_PKCS12_PASSWORD",
        "WAPTINVENTORY_WAPT_CLIENT_PKCS12_PASSWORD",
    ) or config.wapt_config_path


def resolve_local_private_key_secret_source_name() -> Optional[str]:
    return first_present_env_name(
        "WAPTINVENTORY_WAPT_LOCAL_PRIVATE_KEY_SECRET",
        "WAPT_LOCAL_PRIVATE_KEY_SECRET",
    )


def execute_native_wapt_server_request(
    config: BridgeConfig,
    native_wapt_executable_path: str,
    base_url: Optional[str],
    path: str,
    query: Optional[Dict[str, Any]],
    timeout_seconds: float,
) -> Any:
    request_action = build_native_wapt_server_request_action(path, query)
    request_label = build_native_wapt_request_label(base_url, path, query)
    auth_credentials = build_local_wapt_admin_auth_credentials(config)
    private_key_secret = resolve_local_client_private_key_password(config)
    temporary_secret_file_path = None

    try:
        if private_key_secret is not None:
            temporary_secret_file_path = create_temporary_secret_file(private_key_secret)

        command = build_native_wapt_command(
            config,
            native_wapt_executable_path,
            request_action,
            auth_credentials,
            temporary_secret_file_path,
        )

        try:
            completed_process = run_subprocess_with_cleanup(
                command,
                timeout=timeout_seconds,
            )
        except subprocess.TimeoutExpired as exception:
            raise BridgeError(
                ExitCode.NETWORK_FAILURE,
                "The native wapt-get server-request call to %s timed out after %.1f second(s)."
                % (request_label, timeout_seconds),
            ) from exception
        except OSError as exception:
            raise BridgeError(
                ExitCode.NETWORK_FAILURE,
                "Unable to start the native WAPT client %s for %s: %s"
                % (native_wapt_executable_path, request_label, exception),
            ) from exception

        standard_output = completed_process.stdout or ""
        standard_error = sanitize_native_wapt_output(config, completed_process.stderr or "")
        sanitized_output = sanitize_native_wapt_output(config, standard_output)

        if completed_process.returncode != 0:
            raise_native_wapt_bridge_error(
                request_label,
                completed_process.returncode,
                sanitized_output,
                standard_error,
                auth_credentials,
                private_key_secret is not None,
            )

        return parse_native_wapt_json_output(standard_output, request_label)
    finally:
        cleanup_temporary_file(temporary_secret_file_path)


def build_native_wapt_server_request_action(path: str, query: Optional[Dict[str, Any]]) -> str:
    action_path = "/%s" % path.lstrip("/")
    if not query:
        return action_path

    filtered_query = {}
    for key, value in query.items():
        if value is None:
            continue
        filtered_query[key] = value

    if not filtered_query:
        return action_path

    return "%s?%s" % (action_path, urlencode(filtered_query, doseq=True))


def build_native_wapt_request_label(base_url: Optional[str], path: str, query: Optional[Dict[str, Any]]) -> str:
    if base_url:
        return build_request_url(base_url, path, query)

    return build_native_wapt_server_request_action(path, query)


def build_native_wapt_command(
    config: BridgeConfig,
    native_wapt_executable_path: str,
    request_action: str,
    auth_credentials: Optional[Tuple[str, str]],
    private_key_password_file_path: Optional[str],
) -> List[str]:
    command: List[str] = []
    native_arguments: List[str] = []
    use_batch_wrapper = is_batch_script_path(native_wapt_executable_path)
    if use_batch_wrapper:
        command.extend([os.getenv("COMSPEC") or os.getenv("ComSpec") or "cmd.exe", "/d", "/c", native_wapt_executable_path])
    else:
        command.append(native_wapt_executable_path)

    native_arguments.extend([
        "-c",
        config.wapt_config_path or "",
        "--not-interactive",
        "--loglevel=warning",
    ])

    if not config.verify_ssl:
        native_arguments.append("--verify_cert=0")
    elif config.server_ca_cert_path:
        native_arguments.append("--verify_cert=%s" % config.server_ca_cert_path)

    if private_key_password_file_path:
        native_arguments.append("--private-key-passwd=%s" % private_key_password_file_path)

    if auth_credentials is not None:
        native_arguments.append("--wapt-server-user=%s" % auth_credentials[0])
        native_arguments.append("--wapt-server-passwd=%s" % auth_credentials[1])

    native_arguments.extend(["server-request", request_action])

    if use_batch_wrapper:
        command.extend(quote_batch_argument(argument) for argument in native_arguments)
    else:
        command.extend(native_arguments)

    return command


def run_subprocess_with_cleanup(
    command: Sequence[str],
    timeout: float,
) -> subprocess.CompletedProcess[str]:
    process = start_subprocess(command)

    try:
        standard_output, standard_error = process.communicate(timeout=timeout)
    except subprocess.TimeoutExpired:
        kill_subprocess_tree(process)
        raise
    except Exception:
        kill_subprocess_tree(process)
        raise

    return subprocess.CompletedProcess(
        list(command),
        process.returncode,
        standard_output or "",
        standard_error or "",
    )


def start_subprocess(command: Sequence[str]) -> subprocess.Popen[str]:
    popen_kwargs: Dict[str, Any] = {
        "stdin": subprocess.DEVNULL,
        "stdout": subprocess.PIPE,
        "stderr": subprocess.PIPE,
        "text": True,
        "encoding": "utf-8",
        "errors": "replace",
    }

    if os.name == "nt":
        popen_kwargs["creationflags"] = getattr(subprocess, "CREATE_NEW_PROCESS_GROUP", 0)
    else:
        popen_kwargs["start_new_session"] = True

    return subprocess.Popen(list(command), **popen_kwargs)


def kill_subprocess_tree(process: subprocess.Popen[str]) -> None:
    if process.poll() is None:
        try:
            if os.name == "nt":
                subprocess.run(
                    ["taskkill", "/PID", str(process.pid), "/T", "/F"],
                    stdout=subprocess.DEVNULL,
                    stderr=subprocess.DEVNULL,
                    check=False,
                    timeout=5,
                )
            else:
                os.killpg(os.getpgid(process.pid), signal.SIGKILL)
        except ProcessLookupError:
            pass
        except OSError:
            try:
                process.kill()
            except OSError:
                pass

    try:
        process.communicate(timeout=5)
    except subprocess.TimeoutExpired:
        try:
            process.kill()
        except OSError:
            pass

        try:
            process.communicate(timeout=1)
        except subprocess.TimeoutExpired:
            pass


def is_batch_script_path(path: str) -> bool:
    return os.path.splitext(path)[1].lower() in {".cmd", ".bat"}


def quote_batch_argument(value: str) -> str:
    return '"%s"' % value.replace('"', '""')


def create_temporary_secret_file(secret: str) -> str:
    temporary_file = tempfile.NamedTemporaryFile(
        mode="w",
        encoding="utf-8",
        prefix="waptinventory-local-key-",
        suffix=".txt",
        delete=False,
    )
    try:
        temporary_file.write(secret)
        temporary_file.write("\n")
        return temporary_file.name
    finally:
        temporary_file.close()


def cleanup_temporary_file(path: Optional[str]) -> None:
    if not path:
        return

    try:
        os.remove(path)
    except OSError:
        pass


def parse_native_wapt_json_output(output: str, request_label: str) -> Any:
    stripped_output = output.strip()
    if not stripped_output:
        raise BridgeError(
            ExitCode.INVALID_RESPONSE,
            "The native wapt-get server-request call for %s returned no JSON payload." % request_label,
        )

    try:
        return json.loads(stripped_output)
    except json.JSONDecodeError:
        pass

    decoder = json.JSONDecoder()
    for index, character in enumerate(output):
        if character not in "[{":
            continue

        candidate = output[index:].lstrip()
        if not candidate:
            continue

        try:
            payload, _ = decoder.raw_decode(candidate)
            return payload
        except json.JSONDecodeError:
            continue

    raise BridgeError(
        ExitCode.INVALID_RESPONSE,
        "The native wapt-get server-request output for %s is not valid JSON." % request_label,
    )


def raise_native_wapt_bridge_error(
    request_label: str,
    exit_code: int,
    standard_output: str,
    standard_error: str,
    auth_credentials: Optional[Tuple[str, str]],
    has_private_key_secret: bool,
) -> None:
    diagnostic_text = "\n".join(
        segment.strip()
        for segment in (standard_error, standard_output)
        if segment and segment.strip()
    )
    lowered_diagnostic_text = diagnostic_text.lower()

    if contains_any_fragment(lowered_diagnostic_text, "error_code=local_wapt_private_key_secret_required"):
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "The local WAPT private key secret is required to unlock the detected encrypted private key. error_code=local_wapt_private_key_secret_required",
        )

    if contains_any_fragment(lowered_diagnostic_text, "error_code=local_wapt_private_key_secret_invalid"):
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "The local WAPT private key secret was rejected while unlocking the detected encrypted private key. error_code=local_wapt_private_key_secret_invalid",
        )

    if native_output_indicates_invalid_private_key_secret(lowered_diagnostic_text):
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "The local WAPT private key secret was rejected while unlocking the detected encrypted private key. error_code=local_wapt_private_key_secret_invalid",
        )

    if native_output_indicates_missing_private_key_secret(lowered_diagnostic_text):
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "The local WAPT private key secret %s to unlock the detected encrypted private key. error_code=%s"
            % (
                "was rejected while trying" if has_private_key_secret else "is required",
                "local_wapt_private_key_secret_invalid" if has_private_key_secret else "local_wapt_private_key_secret_required",
            ),
        )

    if (
        contains_any_fragment(lowered_diagnostic_text, "error_code=local_wapt_client_certificate_refused")
        or native_output_indicates_local_wapt_client_certificate_refused(lowered_diagnostic_text)
    ):
        raise BridgeError(
            ExitCode.API_FAILURE,
            "The local WAPT client certificate was refused by the server at %s (HTTP 400). error_code=local_wapt_client_certificate_refused"
            % request_label,
        )

    if contains_any_fragment(lowered_diagnostic_text, "error_code=local_wapt_admin_credentials_required"):
        raise BridgeError(
            ExitCode.API_FAILURE,
            build_local_wapt_admin_auth_error_message(request_label, 401, None),
        )

    if contains_any_fragment(lowered_diagnostic_text, "error_code=local_wapt_admin_credentials_invalid"):
        raise BridgeError(
            ExitCode.API_FAILURE,
            build_local_wapt_admin_auth_error_message(request_label, 401, auth_credentials),
        )

    if native_output_indicates_auth_failure(lowered_diagnostic_text):
        raise BridgeError(
            ExitCode.API_FAILURE,
            build_local_wapt_admin_auth_error_message(request_label, 401, auth_credentials),
        )

    message = "The native wapt-get server-request call failed for %s (exit code %s)." % (request_label, exit_code)
    if diagnostic_text:
        message = "%s %s" % (message, truncate_diagnostic_text(diagnostic_text, 300))

    raise BridgeError(ExitCode.API_FAILURE, message)


def native_output_indicates_missing_private_key_secret(diagnostic_text: str) -> bool:
    return contains_any_fragment(
        diagnostic_text,
        "private key is encrypted, but no password",
        "password was not given",
        "password for private key",
        "private key password is required",
    ) and not native_output_indicates_invalid_private_key_secret(diagnostic_text)


def native_output_indicates_invalid_private_key_secret(diagnostic_text: str) -> bool:
    return contains_any_fragment(
        diagnostic_text,
        "bad decrypt",
        "bad password read",
        "invalid password",
        "pass phrase",
        "mac verify failure",
        "incorrect password",
    )


def native_output_indicates_local_wapt_client_certificate_refused(diagnostic_text: str) -> bool:
    return contains_any_fragment(
        diagnostic_text,
        "ssl certificate error",
        "local wapt client certificate was refused",
        "certificate refused",
    ) or (
        contains_any_fragment(diagnostic_text, "http 400", "400 client error", "400 bad request")
        and contains_any_fragment(diagnostic_text, "certificate", "ssl")
    )


def native_output_indicates_auth_failure(diagnostic_text: str) -> bool:
    return contains_any_fragment(
        diagnostic_text,
        "http 401",
        "http 403",
        "401 client error",
        "403 client error",
        "authentication failed",
        "unauthorized",
        "forbidden",
        "login failed",
    )


def truncate_diagnostic_text(text: str, max_length: int) -> str:
    normalized_text = " ".join(line.strip() for line in text.splitlines() if line.strip())
    if len(normalized_text) <= max_length:
        return normalized_text

    return normalized_text[: max_length - 3].rstrip() + "..."


def sanitize_native_wapt_output(config: BridgeConfig, text: str) -> str:
    sanitized_text = text
    for secret_value in (
        secret_env(config.password_env_name),
        resolve_local_client_private_key_password(config),
    ):
        if secret_value:
            sanitized_text = sanitized_text.replace(secret_value, "***")

    return sanitized_text


def build_local_wapt_session_error_message(
    config: BridgeConfig,
    configured_certificate_path: Optional[str],
    configured_private_key_path: Optional[str],
    has_private_key_secret: bool,
    exception: Exception,
) -> str:
    message = str(exception)
    lowered = message.lower()

    if "private key is encrypted, but no password" in lowered or "password was not given" in lowered:
        if has_private_key_secret:
            return "The local WAPT private key secret was rejected while unlocking the detected encrypted private key. error_code=local_wapt_private_key_secret_invalid"

        return "The local WAPT private key secret is required to unlock the detected encrypted private key. error_code=local_wapt_private_key_secret_required"

    if has_private_key_secret and contains_any_fragment(
        lowered,
        "bad decrypt",
        "bad password read",
        "invalid password",
        "pass phrase",
        "mac verify failure",
    ):
        return "The local WAPT private key secret was rejected while unlocking the detected encrypted private key. error_code=local_wapt_private_key_secret_invalid"

    if "can not be found or decrypted" in lowered or "missing private key" in lowered:
        return "The local WAPT client certificate could not be matched with a readable private key. Check the local WAPT console profile and certificate files."

    if configured_certificate_path and configured_private_key_path:
        return "Unable to initialize the local WAPT authenticated session with %s and %s: %s" % (
            configured_certificate_path,
            configured_private_key_path,
            exception,
        )

    return "Unable to initialize the local WAPT authenticated session from %s: %s" % (
        config.wapt_config_path,
        exception,
    )


def adapt_local_pkcs12_error_message(message: str) -> str:
    lowered = message.lower()
    if "no pkcs#12 password was loaded" in lowered:
        return "The local WAPT private key secret is required to unlock the detected encrypted client certificate. error_code=local_wapt_private_key_secret_required"

    if "password loaded from" in lowered and "was rejected" in lowered:
        return "The local WAPT private key secret was rejected while unlocking the detected encrypted client certificate. error_code=local_wapt_private_key_secret_invalid"

    return message


def coerce_response_text(response: Any) -> str:
    text = getattr(response, "text", None)
    if isinstance(text, str):
        return text

    content = getattr(response, "content", b"")
    if isinstance(content, bytes):
        return content.decode("utf-8", errors="replace")

    return str(content)


def resolve_local_wapt_config_path(explicit_config_path: Optional[str]) -> Optional[str]:
    explicit_candidate = coerce_text(explicit_config_path)
    if explicit_candidate:
        return explicit_candidate if os.path.isfile(explicit_candidate) else None

    for candidate_config_path in iter_local_wapt_config_candidates(explicit_config_path):
        if os.path.isfile(candidate_config_path):
            return candidate_config_path

    return None


def resolve_local_wapt_runtime_dir(explicit_runtime_dir: Optional[str]) -> Optional[str]:
    explicit_candidate = coerce_text(explicit_runtime_dir)
    if explicit_candidate:
        return explicit_candidate if os.path.isfile(os.path.join(explicit_candidate, "common.py")) else None

    for candidate_runtime_dir in iter_local_wapt_runtime_candidates(explicit_runtime_dir):
        if os.path.isfile(os.path.join(candidate_runtime_dir, "common.py")):
            return candidate_runtime_dir

    return None


def iter_local_wapt_config_candidates(explicit_config_path: Optional[str]) -> Iterable[str]:
    explicit_candidate = coerce_text(explicit_config_path)
    if explicit_candidate:
        yield explicit_candidate

    local_app_data = os.getenv("LOCALAPPDATA")
    if local_app_data:
        yield os.path.join(local_app_data, "waptconsole", "waptconsole.ini")

    for installation_directory in iter_local_wapt_runtime_candidates(None):
        yield os.path.join(installation_directory, "wapt-get.ini")
        yield os.path.join(installation_directory, "waptconsole.ini")


def iter_local_wapt_runtime_candidates(explicit_runtime_dir: Optional[str]) -> Iterable[str]:
    explicit_candidate = coerce_text(explicit_runtime_dir)
    if explicit_candidate:
        yield explicit_candidate

    system_drive = coerce_text(os.getenv("SystemDrive"))
    if system_drive:
        normalized_system_drive = system_drive.rstrip("\\/")
        yield normalized_system_drive + r"\wapt"
    else:
        yield r"C:\wapt"

    program_files_x86 = os.getenv("ProgramFiles(x86)")
    if program_files_x86:
        yield os.path.join(program_files_x86, "wapt")

    program_files = os.getenv("ProgramFiles")
    if program_files:
        yield os.path.join(program_files, "wapt")


def read_ini_value(file_path: Optional[str], *keys: str) -> Optional[str]:
    if not file_path or not os.path.isfile(file_path):
        return None

    lowered_keys = {key.lower() for key in keys if key}
    try:
        with open(file_path, "r", encoding="utf-8", errors="replace") as handle:
            for raw_line in handle:
                line = raw_line.strip()
                if not line or line.startswith((";", "#", "[")):
                    continue

                separator_index = line.find("=")
                if separator_index <= 0:
                    continue

                key = line[:separator_index].strip().lower()
                if key not in lowered_keys:
                    continue

                value = line[separator_index + 1 :].strip()
                return value or None
    except OSError:
        return None

    return None


def find_first_existing_path(*candidate_paths: Optional[str]) -> Optional[str]:
    for candidate_path in candidate_paths:
        text = coerce_text(candidate_path)
        if text and os.path.isfile(text):
            return text

    return None

def parse_args(argv: Optional[Sequence[str]] = None) -> argparse.Namespace:
    parser = argparse.ArgumentParser(
        description="Query WAPT and emit a WaptInventory bridge snapshot on stdout.",
        epilog=(
            "Examples:\n"
            "  python wapt_inventory_bridge.py --dry-run\n"
            "  python wapt_inventory_bridge.py --server-url https://wapt.local/ "
            "--client-cert client.pem --client-key client.key --timeout 120"
        ),
        formatter_class=argparse.RawDescriptionHelpFormatter,
    )

    parser.add_argument("--server-url", help="Base URL of the WAPT server, for example https://wapt.example.local/.")
    parser.add_argument("--client-pkcs12", dest="client_pkcs12_path", help="Path to the PKCS#12 client certificate (.p12 or .pfx).")
    parser.add_argument("--client-cert", dest="client_cert_path", help="Path to the PEM client certificate.")
    parser.add_argument("--client-key", dest="client_key_path", help="Path to the PEM client private key if it is separate.")
    parser.add_argument("--ca-cert", dest="server_ca_cert_path", help="Path to the CA certificate or bundle used to verify the WAPT server.")

    verify_group = parser.add_mutually_exclusive_group()
    verify_group.add_argument("--verify-ssl", dest="verify_ssl", action="store_true", help="Verify the server TLS certificate.")
    verify_group.add_argument("--no-verify-ssl", dest="verify_ssl", action="store_false", help="Disable server TLS verification.")
    parser.set_defaults(verify_ssl=None)

    parser.add_argument("--timeout", type=float, help="HTTP timeout in seconds.")
    parser.add_argument("--dry-run", action="store_true", help="Skip network calls and emit a local contract-compatible sample snapshot.")
    parser.add_argument(
        "--configuration-test",
        action="store_true",
        help="Run a lightweight real connectivity/authentication check and emit a minimal snapshot.",
    )
    parser.add_argument(
        "--recent-first",
        action="store_true",
        help="Request the most recently seen hosts first when the WAPT API supports host ordering.",
    )
    parser.add_argument("--host-limit", type=int, help="Maximum number of hosts requested from /api/v1/hosts. Omit this option to page through the full estate.")
    parser.add_argument("--max-workers", type=int, default=DEFAULT_MAX_WORKERS, help="Maximum parallel requests for installed packages.")
    parser.add_argument("--package-prefix", help="Restrict installed packages to identifiers that start with this prefix.")
    parser.add_argument("--machines-only", action="store_true", help="Collect machines only and skip installed package retrieval.")
    parser.add_argument("--skip-repository-catalog", action="store_true", help="Skip /api/v3/packages enrichment for lower memory usage.")
    parser.add_argument("--username", help="Optional HTTP Basic authentication username.")
    parser.add_argument(
        "--password-env",
        default="WAPT_PASSWORD",
        help="Environment variable that stores the HTTP Basic authentication password when --username is used.",
    )
    parser.add_argument("--wapt-config", dest="wapt_config_path", help="Optional local WAPT config file to use in automatic local-WAPT mode.")
    parser.add_argument("--wapt-runtime-dir", help="Optional local WAPT runtime directory that contains common.py and the WAPT Python stack.")

    return parser.parse_args(argv)


def build_config(args: argparse.Namespace) -> BridgeConfig:
    verify_ssl = args.verify_ssl
    if verify_ssl is None:
        verify_ssl = parse_bool_env(
            env_first("WAPT_VERIFY_SSL", "WAPTINVENTORY_WAPT_VERIFY_SSL"),
            default=True,
        )

    timeout_seconds = args.timeout
    if timeout_seconds is None:
        timeout_seconds = parse_float_env(
            env_first("WAPT_TIMEOUT_SECONDS", "WAPTINVENTORY_WAPT_TIMEOUT_SECONDS"),
            default=DEFAULT_TIMEOUT_SECONDS,
        )

    config = BridgeConfig(
        server_url=first_non_empty(
            args.server_url,
            env_first("WAPT_SERVER_URL", "WAPTINVENTORY_WAPT_SERVER_URL"),
        ),
        client_pkcs12_path=first_non_empty(
            args.client_pkcs12_path,
            env_first("WAPT_CLIENT_PKCS12", "WAPTINVENTORY_WAPT_CLIENT_PKCS12"),
        ),
        client_pkcs12_password=resolve_pkcs12_password(args),
        client_pkcs12_password_source=resolve_pkcs12_password_source(args),
        client_cert_path=first_non_empty(
            args.client_cert_path,
            env_first("WAPT_CLIENT_CERT", "WAPTINVENTORY_WAPT_CLIENT_CERT"),
        ),
        client_key_path=first_non_empty(
            args.client_key_path,
            env_first("WAPT_CLIENT_KEY", "WAPTINVENTORY_WAPT_CLIENT_KEY"),
        ),
        client_key_password=first_non_empty(
            env_first("WAPT_CLIENT_KEY_PASSWORD", "WAPTINVENTORY_WAPT_CLIENT_KEY_PASSWORD"),
        ),
        server_ca_cert_path=first_non_empty(
            args.server_ca_cert_path,
            env_first("WAPT_CA_CERT", "WAPTINVENTORY_WAPT_CA_CERT"),
        ),
        verify_ssl=verify_ssl,
        timeout_seconds=timeout_seconds,
        dry_run=bool(args.dry_run),
        configuration_test=bool(args.configuration_test),
        recent_first=bool(args.recent_first),
        host_limit=args.host_limit,
        max_workers=args.max_workers,
        package_prefix=coerce_text(args.package_prefix),
        machines_only=bool(args.machines_only),
        skip_repository_catalog=bool(args.skip_repository_catalog),
        username=first_non_empty(
            args.username,
            env_first("WAPT_USERNAME", "WAPTINVENTORY_WAPT_USERNAME"),
        ),
        password_env_name=first_non_empty(args.password_env),
        authentication_mode=first_non_empty(env_first("WAPTINVENTORY_WAPT_AUTHENTICATION_MODE")),
        wapt_config_path=resolve_local_wapt_config_path(first_non_empty(
            args.wapt_config_path,
            env_first("WAPTINVENTORY_WAPT_CONFIG_PATH"),
        )),
        wapt_runtime_dir=resolve_local_wapt_runtime_dir(first_non_empty(
            args.wapt_runtime_dir,
            env_first("WAPTINVENTORY_WAPT_RUNTIME_DIR"),
        )),
    )

    validate_config(config)
    return config


def validate_config(config: BridgeConfig) -> None:
    if config.timeout_seconds <= 0:
        raise BridgeError(ExitCode.INVALID_CONFIGURATION, "The timeout must be greater than zero.")

    if config.host_limit is not None and config.host_limit <= 0:
        raise BridgeError(ExitCode.INVALID_CONFIGURATION, "The host limit must be greater than zero.")

    if config.max_workers <= 0:
        raise BridgeError(ExitCode.INVALID_CONFIGURATION, "The max worker count must be greater than zero.")

    if config.client_pkcs12_path:
        validate_file_path(config.client_pkcs12_path, "PKCS#12 client certificate")

        if pkcs12 is None or serialization is None:
            raise BridgeError(
                ExitCode.INVALID_CONFIGURATION,
                "PKCS#12 client certificates require the cryptography Python package in the configured Python environment.",
            )
    elif config.client_key_path and not config.client_cert_path:
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "A client key was supplied without a matching client certificate.",
        )

    if not config.client_pkcs12_path and config.client_cert_path:
        validate_file_path(config.client_cert_path, "client certificate")

    if not config.client_pkcs12_path and config.client_key_path:
        validate_file_path(config.client_key_path, "client private key")

    if config.server_ca_cert_path:
        validate_file_path(config.server_ca_cert_path, "server CA certificate")

    if config.dry_run:
        return

    if should_use_local_wapt_bridge(config):
        if not config.wapt_config_path:
            raise BridgeError(
                ExitCode.INVALID_CONFIGURATION,
                "No local WAPT configuration file was found. Expected a usable waptconsole.ini or wapt-get.ini profile for automatic local-WAPT mode.",
            )
        return

    if not config.server_url:
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "The WAPT server URL is required unless --dry-run is used.",
        )


def validate_file_path(path: str, label: str) -> None:
    if not os.path.isfile(path):
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "The %s file does not exist: %s" % (label, path),
        )


def normalize_server_url(server_url: Optional[str]) -> str:
    if not server_url:
        raise BridgeError(ExitCode.INVALID_CONFIGURATION, "The WAPT server URL is empty.")

    normalized = server_url.strip()
    if not normalized:
        raise BridgeError(ExitCode.INVALID_CONFIGURATION, "The WAPT server URL is empty.")

    if not normalized.startswith("http://") and not normalized.startswith("https://"):
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "The WAPT server URL must start with http:// or https://.",
        )

    if not normalized.endswith("/"):
        normalized += "/"

    return normalized


def build_http_opener(config: BridgeConfig) -> OpenerDirector:
    context = ssl.create_default_context()
    if not config.verify_ssl:
        context.check_hostname = False
        context.verify_mode = ssl.CERT_NONE
    elif config.server_ca_cert_path:
        try:
            context.load_verify_locations(cafile=config.server_ca_cert_path)
        except (OSError, ssl.SSLError) as exception:
            raise BridgeError(
                ExitCode.INVALID_CONFIGURATION,
                "Unable to load the server CA certificate/bundle: %s" % exception,
            ) from exception

    client_cert_path = config.client_cert_path
    client_key_path = config.client_key_path
    client_key_password = config.client_key_password
    temporary_material_directory = None

    if config.client_pkcs12_path:
        client_cert_path, client_key_path, temporary_material_directory = materialize_pkcs12_client_certificate(
            config.client_pkcs12_path,
            config.client_pkcs12_password,
            config.client_pkcs12_password_source,
        )
        client_key_password = None

    if client_cert_path:
        try:
            context.load_cert_chain(
                certfile=client_cert_path,
                keyfile=client_key_path or None,
                password=client_key_password or None,
            )
        except (OSError, ssl.SSLError) as exception:
            cleanup_temporary_directory(temporary_material_directory)
            raise BridgeError(
                ExitCode.INVALID_CONFIGURATION,
                "Unable to load the client certificate/key: %s" % exception,
            ) from exception

    cleanup_temporary_directory(temporary_material_directory)

    return build_opener(HTTPSHandler(context=context))


def materialize_pkcs12_client_certificate(
    pkcs12_path: str,
    pkcs12_password: Optional[str],
    pkcs12_password_source: Optional[str],
) -> Tuple[str, str, str]:
    if pkcs12 is None or serialization is None:
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "PKCS#12 client certificates require the cryptography Python package in the configured Python environment.",
        )

    try:
        password_bytes = None if pkcs12_password is None else pkcs12_password.encode("utf-8")
    except UnicodeEncodeError as exception:
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "Unable to encode the PKCS#12 password loaded from %s as UTF-8." % format_secret_source(pkcs12_password_source),
        ) from exception

    try:
        with open(pkcs12_path, "rb") as pkcs12_file:
            key, certificate, additional_certificates = pkcs12.load_key_and_certificates(
                pkcs12_file.read(),
                password_bytes,
            )
    except ValueError as exception:
        error_message = str(exception)
        if "Could not deserialize PKCS12 data" in error_message:
            raise BridgeError(
                ExitCode.INVALID_CONFIGURATION,
                "The PKCS#12 client certificate file is not a valid PKCS#12 container.",
            ) from exception

        if pkcs12_password is None:
            raise BridgeError(
                ExitCode.INVALID_CONFIGURATION,
                "No PKCS#12 password was loaded from %s. The PKCS#12 file may require a password."
                % format_secret_source(pkcs12_password_source),
            ) from exception

        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "Unable to open the PKCS#12 client certificate because the password loaded from %s was rejected."
            % format_secret_source(pkcs12_password_source),
        ) from exception
    except OSError as exception:
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "Unable to open the PKCS#12 client certificate file: %s" % exception,
        ) from exception

    if key is None or certificate is None:
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "The PKCS#12 client certificate does not contain a client certificate with private key.",
        )

    temp_directory = tempfile.mkdtemp(prefix="waptinventory-pkcs12-")
    certificate_path = os.path.join(temp_directory, "client-cert.pem")
    private_key_path = os.path.join(temp_directory, "client-key.pem")

    try:
        certificate_pem_parts = [certificate.public_bytes(serialization.Encoding.PEM)]
        for additional_certificate in additional_certificates or []:
            certificate_pem_parts.append(additional_certificate.public_bytes(serialization.Encoding.PEM))

        private_key_pem = key.private_bytes(
            encoding=serialization.Encoding.PEM,
            format=serialization.PrivateFormat.PKCS8,
            encryption_algorithm=serialization.NoEncryption(),
        )

        with open(certificate_path, "wb") as certificate_file:
            certificate_file.write(b"".join(certificate_pem_parts))

        with open(private_key_path, "wb") as private_key_file:
            private_key_file.write(private_key_pem)
    except Exception as exception:
        cleanup_temporary_directory(temp_directory)
        raise BridgeError(
            ExitCode.INVALID_CONFIGURATION,
            "Internal PKCS#12 conversion failed while preparing temporary certificate files: %s" % exception,
        ) from exception

    return certificate_path, private_key_path, temp_directory


def cleanup_temporary_directory(path: Optional[str]) -> None:
    if not path:
        return

    try:
        for root, directories, files in os.walk(path, topdown=False):
            for file_name in files:
                os.remove(os.path.join(root, file_name))
            for directory_name in directories:
                os.rmdir(os.path.join(root, directory_name))
        os.rmdir(path)
    except OSError:
        pass


def build_authorization_header(config: BridgeConfig) -> Optional[str]:
    username = coerce_text(config.username)
    if not username:
        return None

    password = secret_env(config.password_env_name)
    if password is None:
        warn(
            "No password was loaded from %s. Only TLS client certificate authentication will be attempted."
            % (config.password_env_name or "the configured password environment variable")
        )
        return None

    token = base64.b64encode(("%s:%s" % (username, password)).encode("utf-8")).decode("ascii")
    return "Basic %s" % token


def build_request_url(base_url: str, path: str, query: Optional[Dict[str, Any]] = None) -> str:
    relative_path = path.lstrip("/")
    request_url = urljoin(base_url, relative_path)
    if not query:
        return request_url

    filtered_query = {}
    for key, value in query.items():
        if value is None:
            continue
        filtered_query[key] = value

    if not filtered_query:
        return request_url

    return "%s?%s" % (request_url, urlencode(filtered_query, doseq=True))


def collect_snapshot(config: BridgeConfig) -> Dict[str, Any]:
    generated_at_utc = format_datetime_utc(datetime.now(timezone.utc))
    if config.dry_run:
        return build_dry_run_snapshot(generated_at_utc, config.package_prefix, config.machines_only)

    client = build_api_client(config)
    try:
        hosts_payload = fetch_hosts_payload(client, config)

        if config.configuration_test:
            return normalize_snapshot(hosts_payload[:1], {}, {}, generated_at_utc)

        repository_catalog = {}
        if not config.skip_repository_catalog and not config.machines_only:
            repository_catalog = fetch_repository_catalog(client, config.package_prefix)

        packages_by_host_id = {}
        if not config.machines_only:
            packages_by_host_id = fetch_installed_packages_for_hosts(
                client,
                hosts_payload,
                config.max_workers,
                config.package_prefix,
            )

        return normalize_snapshot(hosts_payload, packages_by_host_id, repository_catalog, generated_at_utc)
    finally:
        close_method = getattr(client, "close", None)
        if callable(close_method):
            close_method()


def fetch_hosts_payload(client: Any, config: BridgeConfig) -> List[Any]:
    if config.configuration_test:
        return fetch_limited_hosts_payload(client, 1, recent_first=False)

    if config.host_limit is not None:
        return fetch_limited_hosts_payload(client, config.host_limit, config.recent_first)

    return fetch_all_hosts_payload(client, config)


def fetch_limited_hosts_payload(client: Any, host_limit: int, recent_first: bool) -> List[Any]:
    hosts_query = {
        "limit": host_limit,
        "columns": ",".join(HOST_COLUMNS),
    }

    if recent_first:
        for ordering_query in ({"sort": "-last_seen_on"}, {"orderby": "-last_seen_on"}):
            try:
                hosts_payload = client.get_result("api/v1/hosts", query={**hosts_query, **ordering_query})
                return normalize_hosts_payload(hosts_payload, recent_first=True)
            except BridgeError as exception:
                warn(
                    "The WAPT API did not accept the recent-host ordering hint %s: %s"
                    % (next(iter(ordering_query.items())), exception.message)
                )

        warn(
            "Recent-host ordering is unavailable on this WAPT server. Falling back to the first limited host sample returned by /api/v1/hosts."
        )

    hosts_payload = client.get_result("api/v1/hosts", query=hosts_query)
    return normalize_hosts_payload(hosts_payload, recent_first=recent_first)


def fetch_all_hosts_payload(client: Any, config: BridgeConfig) -> List[Any]:
    collected_hosts: List[Any] = []
    seen_host_ids = set()
    offset = 0

    while True:
        hosts_payload = client.get_result(
            "api/v1/hosts",
            query={
                "limit": DEFAULT_HOST_PAGE_SIZE,
                "offset": offset,
                "columns": ",".join(HOST_COLUMNS),
            },
        )

        normalized_hosts = normalize_hosts_payload(hosts_payload, recent_first=False)
        if not normalized_hosts:
            break

        added_host_count = 0
        for host in normalized_hosts:
            if isinstance(host, dict):
                host_id = coerce_text(host.get("uuid"))
                if host_id:
                    if host_id in seen_host_ids:
                        continue
                    seen_host_ids.add(host_id)

            collected_hosts.append(host)
            added_host_count += 1

        if len(normalized_hosts) < DEFAULT_HOST_PAGE_SIZE:
            break

        if added_host_count == 0:
            warn("Host paging stopped because the WAPT API returned a duplicate page while fetching the full estate.")
            break

        offset += len(normalized_hosts)

    if config.recent_first:
        return sort_hosts_by_recency(collected_hosts)

    return collected_hosts


def normalize_hosts_payload(hosts_payload: Any, recent_first: bool) -> List[Any]:
    if hosts_payload is None:
        hosts_payload = []

    if not isinstance(hosts_payload, list):
        raise BridgeError(
            ExitCode.INVALID_RESPONSE,
            "The /api/v1/hosts response does not contain a JSON array in result.",
        )

    if recent_first:
        return sort_hosts_by_recency(hosts_payload)

    return hosts_payload


def sort_hosts_by_recency(hosts_payload: List[Any]) -> List[Any]:
    return sorted(hosts_payload, key=resolve_host_recency_sort_key, reverse=True)


def resolve_host_recency_sort_key(host_payload: Any) -> str:
    if not isinstance(host_payload, dict):
        return ""

    raw_host_info = host_payload.get("host_info")
    host_info: Dict[str, Any] = raw_host_info if isinstance(raw_host_info, dict) else {}
    return normalize_datetime(first_non_empty(host_payload.get("last_seen_on"), host_info.get("last_seen_on"))) or ""


def fetch_repository_catalog(client: Any, package_prefix: Optional[str]) -> Dict[str, List[Dict[str, Any]]]:
    try:
        repository_payload = client.get_result("api/v3/packages")
    except BridgeError as exception:
        warn("Repository metadata enrichment is unavailable: %s" % exception.message)
        return {}

    if repository_payload is None:
        return {}

    if not isinstance(repository_payload, list):
        warn("Ignoring /api/v3/packages because its payload is not a JSON array.")
        return {}

    catalog: Dict[str, List[Dict[str, Any]]] = {}
    for index, item in enumerate(repository_payload):
        if not isinstance(item, dict):
            warn("Ignoring malformed repository package entry at index %s." % index)
            continue

        package_identifier = coerce_text(item.get("package"))
        if not package_identifier:
            continue
        if not matches_package_prefix(package_identifier, package_prefix):
            continue

        catalog.setdefault(package_identifier, []).append(item)

    return catalog


def fetch_installed_packages_for_hosts(
    client: Any,
    hosts_payload: List[Any],
    max_workers: int,
    package_prefix: Optional[str],
) -> Dict[str, List[Dict[str, Any]]]:
    packages_by_host_id: Dict[str, List[Dict[str, Any]]] = {}
    valid_host_ids = []

    for host in hosts_payload:
        if not isinstance(host, dict):
            continue

        host_id = coerce_text(host.get("uuid"))
        if host_id:
            valid_host_ids.append(host_id)

    if not valid_host_ids:
        return packages_by_host_id

    worker_count = resolve_installed_packages_worker_count(client, max_workers, len(valid_host_ids))
    failure_count = 0
    batch_size = max(worker_count * 8, worker_count)

    with ThreadPoolExecutor(max_workers=worker_count) as executor:
        for host_id_batch in iter_batches(valid_host_ids, batch_size):
            future_by_host_id = {
                executor.submit(fetch_packages_for_host, client, host_id, package_prefix): host_id
                for host_id in host_id_batch
            }

            for future in as_completed(future_by_host_id):
                host_id = future_by_host_id[future]
                try:
                    packages_by_host_id[host_id] = future.result()
                except BridgeError as exception:
                    packages_by_host_id[host_id] = []
                    failure_count += 1
                    warn("Unable to retrieve installed packages for host %s: %s" % (host_id, exception.message))
                except Exception as exception:
                    packages_by_host_id[host_id] = []
                    failure_count += 1
                    warn("Unexpected installed_packages retrieval error for host %s: %s" % (host_id, exception))

    if failure_count > 0:
        warn(
            "Installed package retrieval completed with warnings for %s host(s); synchronization continues with the valid hosts."
            % failure_count
        )

    return packages_by_host_id


def resolve_installed_packages_worker_count(client: Any, max_workers: int, host_count: int) -> int:
    worker_count = min(max_workers, host_count)

    if isinstance(client, LocalWaptApiClient) and client.uses_native_server_request:
        capped_worker_count = min(worker_count, MAX_NATIVE_WAPT_SERVER_REQUEST_WORKERS)
        if capped_worker_count < worker_count:
            warn(
                "Limiting native wapt-get installed_packages requests to %s parallel worker(s) to avoid local process saturation."
                % capped_worker_count
            )

        worker_count = capped_worker_count

    return max(1, worker_count)


def fetch_packages_for_host(client: Any, host_id: str, package_prefix: Optional[str]) -> List[Dict[str, Any]]:
    payload = client.get_result(
        "api/v1/host_data",
        query={
            "uuid": host_id,
            "field": "installed_packages",
        },
        allow_error_codes={"empty_data"},
    )

    payload = normalize_installed_packages_payload(payload, host_id)

    result: List[Dict[str, Any]] = []
    for item in payload:
        if isinstance(item, dict):
            package_identifier = first_non_empty(item.get("package"), item.get("identifier"))
            if not matches_package_prefix(package_identifier, package_prefix):
                continue

            result.append(item)
        else:
            warn("Ignoring malformed installed package entry for host %s." % host_id)

    return result


def normalize_installed_packages_payload(payload: Any, host_id: str) -> List[Any]:
    current_payload = payload

    for _ in range(3):
        if current_payload is None:
            return []

        if isinstance(current_payload, dict) and "installed_packages" in current_payload:
            current_payload = current_payload.get("installed_packages")
            continue

        if isinstance(current_payload, str):
            normalized_payload = current_payload.strip()
            if not normalized_payload:
                return []

            try:
                current_payload = json.loads(normalized_payload)
            except json.JSONDecodeError as exception:
                raise BridgeError(
                    ExitCode.INVALID_RESPONSE,
                    "The installed_packages payload for host %s is not valid JSON: %s" % (host_id, exception),
                ) from exception
            continue

        break

    if not isinstance(current_payload, list):
        raise BridgeError(
            ExitCode.INVALID_RESPONSE,
            "The installed_packages payload for host %s is not a JSON array." % host_id,
        )

    return current_payload


def normalize_snapshot(
    hosts_payload: List[Any],
    packages_by_host_id: Dict[str, List[Dict[str, Any]]],
    repository_catalog: Dict[str, List[Dict[str, Any]]],
    generated_at_utc: str,
) -> Dict[str, Any]:
    machines: List[Dict[str, Any]] = []

    for index, raw_host in enumerate(hosts_payload):
        if not isinstance(raw_host, dict):
            warn("Ignoring malformed host entry at index %s." % index)
            continue

        machine = normalize_machine(raw_host, packages_by_host_id, repository_catalog)
        if machine is not None:
            machines.append(machine)

    return {
        "contractVersion": CONTRACT_VERSION,
        "generatedAtUtc": generated_at_utc,
        "machines": machines,
    }


def normalize_machine(
    raw_host: Dict[str, Any],
    packages_by_host_id: Dict[str, List[Dict[str, Any]]],
    repository_catalog: Dict[str, List[Dict[str, Any]]],
) -> Optional[Dict[str, Any]]:
    host_id = coerce_text(raw_host.get("uuid"))
    raw_host_info = raw_host.get("host_info")
    raw_host_capabilities = raw_host.get("host_capabilities")
    host_info: Dict[str, Any] = raw_host_info if isinstance(raw_host_info, dict) else {}
    host_capabilities: Dict[str, Any] = raw_host_capabilities if isinstance(raw_host_capabilities, dict) else {}

    fully_qualified_domain_name = first_non_empty(
        raw_host.get("computer_fqdn"),
        host_info.get("computer_fqdn"),
        host_capabilities.get("fqdn"),
    )

    hostname = first_non_empty(
        raw_host.get("computer_name"),
        host_info.get("computer_name"),
        derive_hostname_from_fqdn(fully_qualified_domain_name),
    )

    if not host_id and not hostname:
        warn("Ignoring a host entry because both uuid and hostname are missing.")
        return None

    packages = normalize_packages(
        host_id,
        packages_by_host_id.get(host_id or "", []),
        repository_catalog,
    )

    machine: Dict[str, Any] = {
        "waptHostId": host_id,
        "hostname": hostname,
        "fullyQualifiedDomainName": fully_qualified_domain_name,
        "lastContactAtUtc": normalize_datetime(
            first_non_empty(raw_host.get("last_seen_on"), host_info.get("last_seen_on"))
        ),
        "site": first_non_empty(
            raw_host.get("computer_ad_site"),
            host_capabilities.get("site"),
        ),
        "organizationalUnit": coerce_text(raw_host.get("computer_ad_ou")),
        "directoryDistinguishedName": first_non_empty(
            host_capabilities.get("dn"),
            host_info.get("dn"),
            raw_host.get("computer_ad_ou"),
        ),
        "status": first_non_empty(
            raw_host.get("host_status"),
            raw_host.get("status"),
            host_info.get("status"),
            host_capabilities.get("status"),
        ),
        "packages": packages,
    }

    return remove_none_values(machine)


def normalize_packages(
    host_id: Optional[str],
    raw_packages: List[Dict[str, Any]],
    repository_catalog: Dict[str, List[Dict[str, Any]]],
) -> List[Dict[str, Any]]:
    normalized_packages: List[Dict[str, Any]] = []
    host_label = host_id or "unknown-host"

    for raw_package in raw_packages:
        package = normalize_package(raw_package, repository_catalog)
        if package is None:
            warn("Ignoring incomplete package entry for host %s." % host_label)
            continue

        normalized_packages.append(package)

    return normalized_packages


def normalize_package(
    raw_package: Dict[str, Any],
    repository_catalog: Dict[str, List[Dict[str, Any]]],
) -> Optional[Dict[str, Any]]:
    install_status = coerce_text(raw_package.get("install_status"))
    if install_status and install_status.upper() in EXCLUDED_INSTALL_STATUSES:
        # HostPackagesStatus may contain pending installs that are not really present on the machine yet.
        return None

    identifier = first_non_empty(raw_package.get("package"), raw_package.get("identifier"))
    installed_version = first_non_empty(raw_package.get("version"), raw_package.get("installedVersion"))
    if not identifier or not installed_version:
        return None

    repository_entry = select_repository_entry(identifier, raw_package, repository_catalog)

    package = {
        "identifier": identifier,
        "displayName": first_non_empty(
            raw_package.get("name"),
            repository_entry.get("name") if repository_entry else None,
            identifier,
        ),
        "installedVersion": installed_version,
        "repositoryVersion": first_non_empty(
            raw_package.get("repo_version"),
            repository_entry.get("version") if repository_entry else None,
        ),
        "lastReportedAtUtc": normalize_datetime(
            first_non_empty(raw_package.get("created_on"), raw_package.get("install_date"))
        ),
        "description": first_non_empty(
            raw_package.get("description"),
            repository_entry.get("description") if repository_entry else None,
        ),
    }

    return remove_none_values(package)


def select_repository_entry(
    identifier: str,
    raw_package: Dict[str, Any],
    repository_catalog: Dict[str, List[Dict[str, Any]]],
) -> Optional[Dict[str, Any]]:
    candidates = repository_catalog.get(identifier, [])
    if not candidates:
        return None

    architecture = coerce_text(raw_package.get("architecture"))
    locale = coerce_text(raw_package.get("locale"))
    maturity = coerce_text(raw_package.get("maturity"))

    for candidate in candidates:
        if architecture and coerce_text(candidate.get("architecture")) != architecture:
            continue
        if locale and coerce_text(candidate.get("locale")) != locale:
            continue
        if maturity and coerce_text(candidate.get("maturity")) != maturity:
            continue
        return candidate

    return candidates[0]


def build_dry_run_snapshot(generated_at_utc: str, package_prefix: Optional[str], machines_only: bool) -> Dict[str, Any]:
    sample_prefix = package_prefix or "cd48"
    sample_packages = [] if machines_only else [
        {
            "identifier": "%s-firefox-esr" % sample_prefix,
            "displayName": "Mozilla Firefox ESR",
            "installedVersion": "115.19.0-0",
            "repositoryVersion": "115.20.0-0",
            "lastReportedAtUtc": generated_at_utc,
            "description": "Navigateur Firefox ESR",
        },
        {
            "identifier": "%s-7zip" % sample_prefix,
            "displayName": "7-Zip",
            "installedVersion": "24.08-1",
            "repositoryVersion": "24.09-1",
            "lastReportedAtUtc": generated_at_utc,
        },
    ]

    return {
        "contractVersion": CONTRACT_VERSION,
        "generatedAtUtc": generated_at_utc,
        "machines": [
            {
                "waptHostId": "2f8f2e88-0f8a-4df5-9b24-5b9a8c5b7f31",
                "hostname": "PC-ADMIN-01",
                "fullyQualifiedDomainName": "pc-admin-01.contoso.local",
                "lastContactAtUtc": generated_at_utc,
                "site": "Paris",
                "organizationalUnit": "OU=Workstations,OU=Paris,DC=contoso,DC=local",
                "directoryDistinguishedName": "CN=PC-ADMIN-01,OU=Workstations,OU=Paris,DC=contoso,DC=local",
                "status": "CONNECTED",
                "packages": sample_packages,
            },
            {
                "hostname": "PC-LAB-03",
                "directoryDistinguishedName": "CN=PC-LAB-03,OU=Labs,OU=Paris,DC=contoso,DC=local",
                "status": "DISCONNECTED",
                "packages": [],
            },
        ],
    }



def iter_batches(items: Sequence[str], batch_size: int) -> Iterable[Sequence[str]]:
    for start_index in range(0, len(items), batch_size):
        yield items[start_index : start_index + batch_size]


def matches_package_prefix(identifier: Optional[str], package_prefix: Optional[str]) -> bool:
    normalized_identifier = coerce_text(identifier)
    if not normalized_identifier:
        return False

    normalized_prefix = coerce_text(package_prefix)
    if not normalized_prefix:
        return True

    return normalized_identifier.lower().startswith(normalized_prefix.lower())

def normalize_datetime(value: Any) -> Optional[str]:
    if value is None:
        return None

    if isinstance(value, (int, float)):
        return format_datetime_utc(datetime.fromtimestamp(float(value), tz=timezone.utc))

    if isinstance(value, datetime):
        if value.tzinfo is None:
            value = value.replace(tzinfo=timezone.utc)
        return format_datetime_utc(value.astimezone(timezone.utc))

    text = coerce_text(value)
    if not text:
        return None

    candidates = [text]
    if text.endswith("Z"):
        candidates.append(text[:-1] + "+00:00")

    for candidate in candidates:
        try:
            parsed = datetime.fromisoformat(candidate)
            if parsed.tzinfo is None:
                parsed = parsed.replace(tzinfo=timezone.utc)
            return format_datetime_utc(parsed.astimezone(timezone.utc))
        except ValueError:
            continue

    for pattern in (
        "%Y-%m-%d %H:%M:%S.%f",
        "%Y-%m-%d %H:%M:%S",
        "%Y-%m-%dT%H:%M:%S.%f",
        "%Y-%m-%dT%H:%M:%S",
        "%Y-%m-%d",
    ):
        try:
            parsed = datetime.strptime(text, pattern).replace(tzinfo=timezone.utc)
            return format_datetime_utc(parsed)
        except ValueError:
            continue

    return None


def format_datetime_utc(value: datetime) -> str:
    return value.astimezone(timezone.utc).isoformat().replace("+00:00", "Z")


def derive_hostname_from_fqdn(value: Optional[str]) -> Optional[str]:
    fqdn = coerce_text(value)
    if not fqdn:
        return None
    return fqdn.split(".", 1)[0] or None


def choose_single_group(value: Any) -> Optional[str]:
    groups = unique_non_empty_strings(value)
    if len(groups) == 1:
        return groups[0]
    return None


def unique_non_empty_strings(value: Any) -> List[str]:
    if value is None:
        return []

    if isinstance(value, str):
        candidate = value.strip()
        return [candidate] if candidate else []

    if not isinstance(value, list):
        return []

    result = []
    seen = set()
    for item in value:
        text = coerce_text(item)
        if not text:
            continue
        lowered = text.casefold()
        if lowered in seen:
            continue
        seen.add(lowered)
        result.append(text)
    return result


def remove_none_values(value: Dict[str, Any]) -> Dict[str, Any]:
    return {key: item for key, item in value.items() if item is not None}


def coerce_text(value: Any) -> Optional[str]:
    if value is None:
        return None
    if isinstance(value, str):
        text = value.strip()
        return text or None
    text = str(value).strip()
    return text or None


def first_non_empty(*values: Any) -> Optional[str]:
    for value in values:
        text = coerce_text(value)
        if text:
            return text
    return None


def contains_any_fragment(value: str, *fragments: str) -> bool:
    return any(fragment in value for fragment in fragments)


def env_first(*names: str) -> Optional[str]:
    for name in names:
        if not name:
            continue
        value = os.getenv(name)
        if value is not None and value.strip():
            return value.strip()
    return None


def secret_env(name: Optional[str]) -> Optional[str]:
    if not name:
        return None
    return os.getenv(name)


def first_present_env_name(*names: str) -> Optional[str]:
    for name in names:
        if not name:
            continue
        if os.getenv(name) is not None:
            return name
    return None


def resolve_pkcs12_password_source(args: argparse.Namespace) -> Optional[str]:
    return first_present_env_name(
        "WAPT_CLIENT_PKCS12_PASSWORD",
        "WAPTINVENTORY_WAPT_CLIENT_PKCS12_PASSWORD",
    ) or first_non_empty(args.password_env)


def resolve_pkcs12_password(args: argparse.Namespace) -> Optional[str]:
    return secret_env(resolve_pkcs12_password_source(args))


def format_secret_source(source_name: Optional[str]) -> str:
    return "environment variable %s" % source_name if source_name else "the configured environment variable"


def parse_bool_env(value: Optional[str], default: bool) -> bool:
    if value is None:
        return default

    normalized = value.strip().lower()
    if normalized in {"1", "true", "yes", "on"}:
        return True
    if normalized in {"0", "false", "no", "off"}:
        return False
    return default


def parse_float_env(value: Optional[str], default: float) -> float:
    if value is None:
        return default

    try:
        return float(value)
    except ValueError:
        warn("Ignoring invalid float environment value: %s" % value)
        return default


def warn(message: str) -> None:
    sys.stderr.write("[warn] %s\n" % message)


def error(message: str) -> None:
    sys.stderr.write("[error] %s\n" % message)


def main(argv: Optional[Sequence[str]] = None) -> int:
    try:
        args = parse_args(argv)
        config = build_config(args)
        snapshot = collect_snapshot(config)
        json.dump(snapshot, sys.stdout, ensure_ascii=True, separators=(",", ":"))
        sys.stdout.write("\n")
        return int(ExitCode.SUCCESS)
    except BridgeError as exception:
        error(exception.message)
        return int(exception.exit_code)
    except KeyboardInterrupt:
        error("Bridge execution cancelled.")
        return int(ExitCode.UNEXPECTED_FAILURE)
    except Exception as exception:
        error("Unexpected bridge failure: %s" % exception)
        return int(ExitCode.UNEXPECTED_FAILURE)


if __name__ == "__main__":
    sys.exit(main())