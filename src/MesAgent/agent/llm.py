# -*- coding: utf-8 -*-
"""
Lớp gọi LLM thống nhất cho Always-on MES Agent:
- Hỗ trợ 2 nhà cung cấp thật: Anthropic Claude API & Google Gemini API (routing 2 bậc: live / handover / dreaming).
- Hỗ trợ provider='mock' tất định theo luật xưởng để kiểm thử E2E không cần API key thật.
- Theo dõi và chặn vượt ngân sách token/ngày (circuit breaker) tại logs/usage_YYYY-MM-DD.json.
"""
from __future__ import annotations

import json
import logging
import re
import threading
import time
import unicodedata
from datetime import datetime
from email.utils import parsedate_to_datetime
from pathlib import Path
from typing import Any, Callable

from .config import get_secret_env


SYSTEM_CACHE_SPLIT = "\n\n<<<CACHE_SPLIT>>>\n\n"


class BudgetExceededError(RuntimeError):
    pass


class TokenBudget:
    def __init__(
        self,
        log_dir: str | Path,
        daily_limit: int,
        file_prefix: str = "usage",
        zero_means_disabled: bool = False,
    ):
        self.log_dir = Path(log_dir)
        self.daily_limit = max(0, int(daily_limit))
        self.file_prefix = file_prefix
        self.zero_means_disabled = zero_means_disabled
        self._lock = threading.Lock()

    def _file(self) -> Path:
        self.log_dir.mkdir(parents=True, exist_ok=True)
        return self.log_dir / f"{self.file_prefix}_{datetime.now().strftime('%Y%m%d')}.json"

    def _read_today_unlocked(self) -> dict[str, int]:
        p = self._file()
        empty = {
            "input_tokens": 0,
            "output_tokens": 0,
            "cache_read_input_tokens": 0,
            "cache_creation_input_tokens": 0,
            "calls": 0,
        }
        if not p.exists():
            return empty
        try:
            return json.loads(p.read_text(encoding="utf-8-sig"))
        except Exception:
            return empty

    def read_today(self) -> dict[str, int]:
        with self._lock:
            return self._read_today_unlocked()

    def effective_tokens_today(self) -> int:
        u = self.read_today()
        return int(
            round(
                int(u.get("input_tokens", 0))
                + int(u.get("cache_creation_input_tokens", 0))
                + int(u.get("output_tokens", 0))
                + 0.1 * int(u.get("cache_read_input_tokens", 0))
            )
        )

    def is_exceeded(self) -> tuple[bool, int, int]:
        total = self.effective_tokens_today()
        if self.daily_limit <= 0:
            if self.zero_means_disabled:
                return True, total, 0
            return False, total, self.daily_limit
        return total >= self.daily_limit, total, self.daily_limit

    def check(self) -> None:
        exceeded, total, limit = self.is_exceeded()
        if exceeded:
            raise BudgetExceededError(f"Đã chạm trần ngân sách token ngày ({total}/{limit}).")

    def record(self, in_tok: int, out_tok: int, cache_read_tok: int = 0, cache_creation_tok: int = 0) -> None:
        with self._lock:
            u = self._read_today_unlocked()
            u["input_tokens"] = int(u.get("input_tokens", 0)) + max(0, int(in_tok))
            u["output_tokens"] = int(u.get("output_tokens", 0)) + max(0, int(out_tok))
            u["cache_read_input_tokens"] = int(u.get("cache_read_input_tokens", 0)) + max(0, int(cache_read_tok))
            u["cache_creation_input_tokens"] = int(u.get("cache_creation_input_tokens", 0)) + max(0, int(cache_creation_tok))
            u["calls"] = int(u.get("calls", 0)) + 1
            self._file().write_text(json.dumps(u, ensure_ascii=False, indent=2), encoding="utf-8")


class LlmClient:
    def __init__(
        self,
        cfg: dict[str, Any],
        log: logging.Logger,
        budget_prefix: str = "usage",
        daily_limit_override: int | None = None,
        zero_means_disabled: bool = False,
    ):
        self.cfg = cfg
        self.llm_cfg = cfg["llm"]
        self.provider = str(self.llm_cfg.get("provider", "anthropic")).lower()
        self.log = log
        limit = (
            int(daily_limit_override)
            if daily_limit_override is not None
            else int(cfg["worker"].get("daily_token_budget", 1200000))
        )
        self.budget = TokenBudget(
            cfg["log_dir"],
            limit,
            file_prefix=budget_prefix,
            zero_means_disabled=zero_means_disabled,
        )
        self._effort_disabled = False
        self._ctx_edit_disabled = False  # Dreaming: tự tắt context editing nếu API từ chối (beta)

    def reload_config(self, cfg: dict[str, Any], daily_limit_override: int | None = None) -> None:
        self.cfg = cfg
        self.llm_cfg = cfg["llm"]
        self.provider = str(self.llm_cfg.get("provider", "anthropic")).lower()
        limit = (
            int(daily_limit_override)
            if daily_limit_override is not None
            else int(cfg["worker"].get("daily_token_budget", 1200000))
        )
        self.budget.daily_limit = max(0, limit)

    def model_for(self, tier: str) -> str:
        models = self.llm_cfg.get("models", {}).get(self.provider, {})
        return str(models.get(tier) or models.get("live") or "mock-deterministic")

    def run_tool_loop(
        self,
        tier: str,
        system_prompt: str,
        user_prompt: str,
        tools: list[dict[str, Any]],
        executor: Callable[[str, dict[str, Any]], dict[str, Any]],
        max_turns: int = 8,
        mock_context: dict[str, Any] | None = None,
        bypass_budget: bool = False,
        on_turn: Callable[[], None] | None = None,
        on_heartbeat: Callable[[], None] | None = None,
        is_stopping: Callable[[], bool] | None = None,
    ) -> dict[str, Any]:
        if not bypass_budget:
            self.budget.check()
        if self.provider == "mock":
            return self._run_mock(tier, executor, mock_context or {})
        if self.provider == "anthropic":
            return self._run_anthropic(tier, system_prompt, user_prompt, tools, executor, max_turns, on_turn, on_heartbeat, is_stopping)
        if self.provider == "gemini":
            return self._run_gemini(tier, system_prompt, user_prompt, tools, executor, max_turns, on_turn, on_heartbeat, is_stopping)
        raise ValueError(f"Provider LLM không được hỗ trợ: {self.provider}")

    @staticmethod
    def _extract_status_code(exc: Exception) -> int | None:
        for attr in ("status_code", "code"):
            val = getattr(exc, attr, None)
            if val is not None:
                try:
                    return int(val)
                except (TypeError, ValueError):
                    pass
        resp = getattr(exc, "response", None)
        if resp is not None:
            sc = getattr(resp, "status_code", None)
            if sc is not None:
                try:
                    return int(sc)
                except (TypeError, ValueError):
                    pass
        return None

    @staticmethod
    def _extract_retry_after(exc: Exception) -> float | None:
        resp = getattr(exc, "response", None)
        headers = getattr(resp, "headers", None) if resp is not None else getattr(exc, "headers", None)
        if not headers or not hasattr(headers, "get"):
            return None
        raw = headers.get("retry-after") or headers.get("Retry-After")
        if not raw:
            return None
        s = str(raw).strip()
        try:
            return max(0.0, float(s))
        except ValueError:
            try:
                dt = parsedate_to_datetime(s)
                now = datetime.now(dt.tzinfo) if dt.tzinfo else datetime.now()
                return max(0.0, (dt - now).total_seconds())
            except Exception:
                return None

    @classmethod
    def _is_retryable_error(cls, exc: Exception) -> bool:
        status = cls._extract_status_code(exc)
        if status is not None:
            if status in (429, 500, 502, 503, 529):
                return True
            if 400 <= status < 500:
                return False
        if isinstance(exc, (TimeoutError, ConnectionError)):
            return True
        mro_names = " ".join(c.__name__ for c in type(exc).__mro__)
        retry_markers = ("Timeout", "Connection", "ConnectError", "NetworkError", "RemoteProtocolError", "TransportError", "ReadError", "WriteError")
        return any(m in mro_names for m in retry_markers)

    def _call_with_retry(
        self,
        fn: Callable[[], Any],
        provider_name: str,
        on_turn: Callable[[], None] | None = None,
        on_heartbeat: Callable[[], None] | None = None,
        is_stopping: Callable[[], bool] | None = None,
    ) -> Any:
        delays = (5.0, 15.0, 45.0)
        for attempt in range(len(delays) + 1):
            try:
                return fn()
            except Exception as exc:
                self._notify_turn(on_turn)
                if attempt >= len(delays) or not self._is_retryable_error(exc):
                    raise
                retry_after = self._extract_retry_after(exc)
                wait_sec = min(60.0, retry_after) if (retry_after is not None and retry_after > 0) else delays[attempt]
                self.log.warning("%s lỗi tạm thời (thử lại %d/%d sau %.1fs): %s", provider_name, attempt + 1, len(delays), wait_sec, exc)
                deadline = time.monotonic() + wait_sec
                while True:
                    if is_stopping is not None and is_stopping():
                        raise
                    if on_heartbeat is not None:
                        try:
                            on_heartbeat()
                        except Exception:
                            pass
                    rem = deadline - time.monotonic()
                    if rem <= 0:
                        break
                    time.sleep(min(1.0, rem))

    def _notify_turn(self, on_turn: Callable[[], None] | None) -> None:
        if on_turn is not None:
            try:
                on_turn()
            except Exception as exc:
                self.log.warning("Gia hạn lease sau turn LLM thất bại (bỏ qua): %s", exc)

    # ------------------------------------------------------------------ Anthropic Claude
    @staticmethod
    def _build_system_blocks(system_prompt: str, tier: str, prompt_cache: bool, ttl_cfg: str = "1h") -> Any:
        """Dựng tham số `system`: tách phần tĩnh/động theo SYSTEM_CACHE_SPLIT, mỗi khối một breakpoint cache.
        TTL 1h cho live/handover/chat (khi ttl_cfg là '1h'); dreaming giữ 5 phút."""
        if not (prompt_cache and system_prompt.strip()):
            return system_prompt.replace(SYSTEM_CACHE_SPLIT, "\n\n---\n\n")
        cc: dict[str, Any] = {"type": "ephemeral"}
        ttl = str(ttl_cfg or "").strip().lower()
        if tier in ("live", "handover", "chat") and ttl == "1h":
            cc["ttl"] = ttl
        parts = [p for p in system_prompt.split(SYSTEM_CACHE_SPLIT, 1) if p.strip()]
        return [{"type": "text", "text": p, "cache_control": dict(cc)} for p in parts]

    def _create_message(self, client: Any, tier: str, kw: dict[str, Any]) -> Any:
        """Gọi Messages API. Live/handover/chat: như cũ. Dreaming: API beta với context editing (xóa kết quả tool cũ khi ngữ cảnh dài),
        và chuyển sang stream nếu SDK từ chối kiểu không-stream vì max_tokens lớn."""
        if tier != "dreaming":
            return client.messages.create(**kw)
        target = client.messages
        call_kw = dict(kw)
        if not self._ctx_edit_disabled:
            target = client.beta.messages
            call_kw["betas"] = ["context-management-2025-06-27"]
            call_kw["context_management"] = {"edits": [{"type": "clear_tool_uses_20250919"}]}
        try:
            return target.create(**call_kw)
        except Exception as exc:
            low = str(exc).lower()
            if self._extract_status_code(exc) is None and "streaming" in low:
                self.log.info("SDK yêu cầu stream cho max_tokens=%s — chuyển sang stream.", call_kw.get("max_tokens"))
                with target.stream(**call_kw) as st:
                    return st.get_final_message()
            raise

    def _run_anthropic(
        self,
        tier: str,
        system_prompt: str,
        user_prompt: str,
        tools: list[dict[str, Any]],
        executor: Callable[[str, dict[str, Any]], dict[str, Any]],
        max_turns: int,
        on_turn: Callable[[], None] | None = None,
        on_heartbeat: Callable[[], None] | None = None,
        is_stopping: Callable[[], bool] | None = None,
    ) -> dict[str, Any]:
        import anthropic  # type: ignore

        api_key = get_secret_env(self.llm_cfg.get("api_key_env", "MES_AGENT_LLM_API_KEY"))
        if not api_key:
            raise RuntimeError("Thiếu biến môi trường khóa API LLM cho Anthropic.")
        # Dreaming suy nghĩ lâu + trả nhiều token -> timeout 600 s; live/handover/chat giữ 90 s.
        client = anthropic.Anthropic(api_key=api_key, timeout=(600.0 if tier == "dreaming" else 90.0), max_retries=0)
        model = self.model_for(tier)
        messages: list[dict[str, Any]] = [{"role": "user", "content": user_prompt}]
        total_in, total_out = 0, 0
        total_cache_read, total_cache_creation = 0, 0
        final_text = ""

        prompt_cache = bool(self.llm_cfg.get("prompt_cache", True))
        if tier == "dreaming":
            wcfg = self.cfg.get("worker") or {}
            try:
                max_tok = max(4096, int(wcfg.get("max_tokens_dreaming", 32000)))
            except (TypeError, ValueError):
                max_tok = 32000
            raw_eff_d = str(wcfg.get("dreaming_effort", "high") or "").strip().lower()
            effort: str | None = raw_eff_d if raw_eff_d in ("low", "medium", "high", "xhigh") else None
        elif tier == "handover":
            max_tok = 8192
            effort = "medium"
        else:
            raw_mt = self.llm_cfg.get("max_tokens_live")
            if raw_mt is None:
                raw_mt = (self.cfg.get("worker") or {}).get("max_tokens_live", 4096)
            max_tok = int(raw_mt)
            raw_eff = self.llm_cfg.get("effort_live")
            if raw_eff is None:
                raw_eff = (self.cfg.get("worker") or {}).get("effort_live", "low")
            effort = str(raw_eff).strip() or None

        raw_ttl = self.llm_cfg.get("cache_ttl_live")
        if raw_ttl is None:
            raw_ttl = (self.cfg.get("worker") or {}).get("cache_ttl_live", "1h")
        system_arg: Any = self._build_system_blocks(system_prompt, tier, prompt_cache, str(raw_ttl).strip())
        if isinstance(system_arg, list):
            self.log.debug("System prompt tách %d khối cache: %s ký tự", len(system_arg), [len(b["text"]) for b in system_arg])

        try:
            for turn in range(1, max_turns + 1):
                create_kwargs: dict[str, Any] = {
                    "model": model,
                    "max_tokens": max_tok,
                    "system": system_arg,
                    "tools": tools,
                    "messages": messages,
                }
                if prompt_cache:
                    create_kwargs["cache_control"] = {"type": "ephemeral"}
                if effort and not self._effort_disabled:
                    create_kwargs["output_config"] = {"effort": effort}

                try:
                    resp = self._call_with_retry(
                        lambda kw=create_kwargs: self._create_message(client, tier, kw),
                        "Anthropic",
                        on_turn=on_turn,
                        on_heartbeat=on_heartbeat,
                        is_stopping=is_stopping,
                    )
                except Exception as exc:
                    err_txt = str(exc).lower()
                    if (
                        tier == "dreaming"
                        and not self._ctx_edit_disabled
                        and self._extract_status_code(exc) == 400
                        and ("context_management" in err_txt or "context-management" in err_txt or "beta" in err_txt)
                    ):
                        self._ctx_edit_disabled = True
                        self.log.warning("Anthropic API trả 400 do context editing (beta) — tắt trong tiến trình, gọi lại kiểu cũ (%s).", exc)
                        resp = self._call_with_retry(
                            lambda kw=create_kwargs: self._create_message(client, tier, kw),
                            "Anthropic",
                            on_turn=on_turn,
                            on_heartbeat=on_heartbeat,
                            is_stopping=is_stopping,
                        )
                    elif (
                        "output_config" in create_kwargs
                        and self._extract_status_code(exc) == 400
                        and ("effort" in err_txt or "output_config" in err_txt)
                    ):
                        self._effort_disabled = True
                        self.log.warning("Anthropic API trả 400 do tham số effort — bỏ output_config trong tiến trình (%s).", exc)
                        create_kwargs.pop("output_config", None)
                        resp = self._call_with_retry(
                            lambda kw=create_kwargs: self._create_message(client, tier, kw),
                            "Anthropic",
                            on_turn=on_turn,
                            on_heartbeat=on_heartbeat,
                            is_stopping=is_stopping,
                        )
                    else:
                        raise

                self._notify_turn(on_turn)
                stop_reason = getattr(resp, "stop_reason", "") or ""
                if stop_reason == "max_tokens":
                    self.log.warning("Anthropic dừng giữa chừng do max_tokens=%d (tier=%s, turn=%d/%d).", max_tok, tier, turn, max_turns)

                usage = getattr(resp, "usage", None)
                if usage:
                    total_in += int(getattr(usage, "input_tokens", 0) or 0)
                    total_out += int(getattr(usage, "output_tokens", 0) or 0)
                    total_cache_read += int(getattr(usage, "cache_read_input_tokens", 0) or 0)
                    total_cache_creation += int(getattr(usage, "cache_creation_input_tokens", 0) or 0)

                assistant_blocks = []
                tool_results = []
                text_parts = []
                for b in resp.content:
                    btype = getattr(b, "type", "")
                    if btype == "text":
                        text_parts.append(b.text)
                        assistant_blocks.append({"type": "text", "text": b.text})
                    elif btype == "tool_use":
                        assistant_blocks.append({"type": "tool_use", "id": b.id, "name": b.name, "input": b.input})
                        res = executor(b.name, b.input or {})
                        tool_results.append(
                            {
                                "type": "tool_result",
                                "tool_use_id": b.id,
                                "content": json.dumps(res, ensure_ascii=False),
                            }
                        )
                if text_parts:
                    final_text = "\n".join(text_parts)
                self.log.info(
                    "Anthropic %s turn %d/%d: stop=%s, tool_calls=%d, tok=%d/%d, cache r/w=%d/%d",
                    model,
                    turn,
                    max_turns,
                    stop_reason,
                    len(tool_results),
                    total_in,
                    total_out,
                    total_cache_read,
                    total_cache_creation,
                )
                messages.append({"role": "assistant", "content": assistant_blocks})
                if not tool_results:
                    break
                messages.append({"role": "user", "content": tool_results})
        finally:
            if (total_in + total_out + total_cache_read + total_cache_creation) > 0:
                self.budget.record(total_in, total_out, total_cache_read, total_cache_creation)
        return {
            "provider": "anthropic",
            "model": model,
            "summary": final_text,
            "in_tokens": total_in,
            "out_tokens": total_out,
            "cache_read_input_tokens": total_cache_read,
            "cache_creation_input_tokens": total_cache_creation,
        }

    # ------------------------------------------------------------------ Google Gemini
    def _run_gemini(
        self,
        tier: str,
        system_prompt: str,
        user_prompt: str,
        tools: list[dict[str, Any]],
        executor: Callable[[str, dict[str, Any]], dict[str, Any]],
        max_turns: int,
        on_turn: Callable[[], None] | None = None,
        on_heartbeat: Callable[[], None] | None = None,
        is_stopping: Callable[[], bool] | None = None,
    ) -> dict[str, Any]:
        from google import genai  # type: ignore
        from google.genai import types  # type: ignore

        api_key = get_secret_env(self.llm_cfg.get("api_key_env", "MES_AGENT_LLM_API_KEY"))
        if not api_key:
            raise RuntimeError("Thiếu biến môi trường khóa API LLM cho Gemini.")
        client = genai.Client(api_key=api_key, http_options=types.HttpOptions(timeout=90_000))
        model = self.model_for(tier)

        decls = []
        for t in tools:
            decls.append(
                types.FunctionDeclaration(
                    name=t["name"],
                    description=t["description"],
                    parameters_json_schema=t["input_schema"],
                )
            )
        tool_cfg = [types.Tool(function_declarations=decls)]
        contents: list[Any] = [types.Content(role="user", parts=[types.Part.from_text(text=user_prompt)])]
        total_in, total_out = 0, 0
        final_text = ""

        try:
            for _ in range(max_turns):
                resp = self._call_with_retry(
                    lambda: client.models.generate_content(
                        model=model,
                        contents=contents,
                        config=types.GenerateContentConfig(
                            system_instruction=system_prompt.replace(SYSTEM_CACHE_SPLIT, "\n\n---\n\n"),
                            tools=tool_cfg,
                            temperature=0.2,
                        ),
                    ),
                    "Gemini",
                    on_turn=on_turn,
                    on_heartbeat=on_heartbeat,
                    is_stopping=is_stopping,
                )
                self._notify_turn(on_turn)
                um = getattr(resp, "usage_metadata", None)
                if um:
                    total_in += int(getattr(um, "prompt_token_count", 0) or 0)
                    total_out += int(getattr(um, "candidates_token_count", 0) or 0)

                cand = resp.candidates[0] if resp.candidates else None
                if not cand or not cand.content:
                    break
                contents.append(cand.content)
                fn_calls = [p.function_call for p in (cand.content.parts or []) if getattr(p, "function_call", None)]
                txt_parts = [p.text for p in (cand.content.parts or []) if getattr(p, "text", None)]
                if txt_parts:
                    final_text = "\n".join(txt_parts)
                if not fn_calls:
                    break

                reply_parts = []
                for fc in fn_calls:
                    args = dict(fc.args) if fc.args else {}
                    res = executor(fc.name, args)
                    reply_parts.append(types.Part.from_function_response(name=fc.name, response=res))
                contents.append(types.Content(role="user", parts=reply_parts))
        finally:
            if (total_in + total_out) > 0:
                self.budget.record(total_in, total_out)
        return {"provider": "gemini", "model": model, "summary": final_text, "in_tokens": total_in, "out_tokens": total_out}

    # ------------------------------------------------------------------ Mock tất định cho E2E test offline
    def _run_mock(
        self,
        tier: str,
        executor: Callable[[str, dict[str, Any]], dict[str, Any]],
        ctx: dict[str, Any],
    ) -> dict[str, Any]:
        """Mô phỏng chính xác quyết định của Agent bằng đúng các tool thật để kiểm thử đầu cuối 100% không cần mạng."""
        if tier == "chat" or "chat_question" in ctx:
            q = str(ctx.get("chat_question") or "").strip()
            m_res = executor("sql_read_query", {"query_name": "machines_now"})
            m_rows = m_res.get("rows") or []
            running = sum(1 for r in m_rows if int(r.get("Status") or 0) == 1)
            stopped = sum(1 for r in m_rows if int(r.get("Status") or 0) in (2, 3))
            ans = (
                f"[Mock Trợ lý AI] Em đã tra cứu dữ liệu hiện tại cho câu hỏi \"{q[:120]}\":\n"
                f"- Tổng số máy đang theo dõi: {len(m_rows)} máy (đang chạy: {running} máy, dừng/lỗi: {stopped} máy)."
            )
            return {"provider": "mock", "model": "mock-deterministic", "summary": ans, "in_tokens": 0, "out_tokens": 0}

        events = ctx.get("events") or []
        if not events:
            return {"provider": "mock", "model": "mock-deterministic", "summary": "Không có sự kiện", "in_tokens": 0, "out_tokens": 0}

        ev0 = events[-1]
        ev_type = str(ev0.get("EventType") or "")
        mc = str(ev0.get("MachineCode") or "")
        pl = json.loads(ev0.get("PayloadJson") or "{}")
        today = datetime.now().strftime("%Y%m%d")

        if ev_type == "DOWNTIME_SUBMIT":
            reason = str(pl.get("reason") or "")
            l2 = pl.get("reasonL2") or []
            wf = str(pl.get("workflowStatus") or "")
            note = str(pl.get("note") or "")
            stop_min = round(float(pl.get("stopSec") or 0) / 60.0, 1)
            raw_slug = l2[0] if l2 else reason
            ascii_slug = unicodedata.normalize("NFKD", raw_slug.replace("đ", "d").replace("Đ", "D")).encode("ascii", "ignore").decode("ascii")
            slug = re.sub(r"[^a-z0-9]+", "-", ascii_slug.lower()).strip("-")[:24] or "downtime"
            task_id = f"T-{today}-{mc}-{slug}"

            if wf == "RESOLVED":
                shots_res = executor("sql_read_query", {"query_name": "recent_shots", "params": {"machine_code": mc, "limit": 10}})
                rows = shots_res.get("rows") or []
                total_recent = sum(int(r.get("ShotDelta") or 1) for r in rows)
                if total_recent >= 5:
                    md = (
                        f"# Task {task_id} — Máy {mc}\n\n"
                        f"- Trạng thái: `monitoring`\n"
                        f"- Máy: `[[{mc}]]` | Lý do: `{reason}` | Cấp 2: `{', '.join(l2) or '-'}`\n"
                        f"- Đối chiếu thực tế: Đã xác nhận {total_recent} shot mới trong dbo.Shot -> chuyển sang theo dõi 24h.\n"
                        f"- Ghi chú: {note or '-'}\n"
                    )
                    executor(
                        "upsert_task",
                        {
                            "task_id": task_id,
                            "machine_code": mc,
                            "title": f"{mc}: {pl.get('reasonName') or reason} ({', '.join(l2) or 'đã xử lý'})",
                            "status": "monitoring",
                            "severity": "INFO",
                            "summary": f"Đã xử lý xong và đối chiếu có {total_recent} shot chạy đều -> chuyển theo dõi 24h.",
                            "markdown_content": md,
                        },
                    )
                    executor("append_daily_note", {"text": f"{mc} đã xử lý xong ({', '.join(l2) or reason}), xác nhận {total_recent} shot -> monitoring."})
                    return {"provider": "mock", "model": "mock-deterministic", "summary": f"RESOLVED verified ({total_recent} shots) -> monitoring", "in_tokens": 0, "out_tokens": 0}
                else:
                    md = (
                        f"# Task {task_id} — Máy {mc}\n\n"
                        f"- Trạng thái: `open`\n"
                        f"- Máy: `[[{mc}]]` | Lý do: `{reason}` | Cấp 2: `{', '.join(l2) or '-'}`\n"
                        f"- Đối chiếu thực tế: Báo `RESOLVED` nhưng mới ghi nhận {total_recent} shot (< 5) -> giữ `open` và hẹn kiểm tra lại sau 10 phút.\n"
                    )
                    executor(
                        "upsert_task",
                        {
                            "task_id": task_id,
                            "machine_code": mc,
                            "title": f"{mc}: Chờ xác nhận shot sau xử lý ({', '.join(l2) or reason})",
                            "status": "open",
                            "severity": "WARN",
                            "summary": f"Báo đã xử lý nhưng mới thấy {total_recent} shot -> giữ open, hẹn kiểm tra lại sau 10 phút.",
                            "markdown_content": md,
                        },
                    )
                    executor("schedule_followup", {"delay_min": 10, "machine_code": mc, "ref_task_id": task_id, "reason": "Đối chiếu lại dbo.Shot sau RESOLVED"})
                    executor(
                        "publish_outbox",
                        {
                            "kind": "ALERT",
                            "severity": "WARN",
                            "title": f"Chưa thấy shot sau khi báo xử lý xong",
                            "body_md": f"Máy {mc} vừa được đánh dấu Đã xử lý xong nhưng đối chiếu dbo.Shot chỉ thấy {total_recent} shot. Đề nghị kiểm tra tín hiệu đếm shot / máy đã vào tự động chưa.",
                            "dedup_key": f"RES_NOSHOT:{mc}:{today}",
                            "machine_code": mc,
                            "ref_task_id": task_id,
                        },
                    )
                    return {"provider": "mock", "model": "mock-deterministic", "summary": "RESOLVED chưa đủ shot -> giữ open + hẹn 10 phút", "in_tokens": 0, "out_tokens": 0}

            md = (
                f"# Task {task_id} — Máy {mc}\n\n"
                f"- Trạng thái: `open`\n"
                f"- Máy: `[[{mc}]]` | Dừng: `{stop_min} phút`\n"
                f"- Lý do: `{reason}` ({pl.get('reasonName') or ''}) | Cấp 2: `{', '.join(l2) or '-'}`\n"
                f"- Workflow: `{wf or 'CHUA_CHON'}` | Người báo: `{ev0.get('ActorName') or '-'}`\n"
                f"- Ghi chú: {note or '-'}\n"
            )
            executor(
                "upsert_task",
                {
                    "task_id": task_id,
                    "machine_code": mc,
                    "title": f"{mc}: {pl.get('reasonName') or reason} ({', '.join(l2) or f'{stop_min}p'})",
                    "status": "open",
                    "severity": "HIGH" if stop_min >= 30 else "WARN",
                    "summary": f"Dừng {stop_min} phút · Cấp 2: {', '.join(l2) or '-'} · Trạng thái: {wf or '-'} · {note or ''}".strip(),
                    "markdown_content": md,
                },
            )
            executor("append_daily_note", {"text": f"{mc} dừng {stop_min}p ({reason} / {', '.join(l2) or '-'}), trạng thái {wf or '-'}."})
            if wf == "REPORTED_TECH":
                executor("schedule_followup", {"delay_min": 45, "machine_code": mc, "ref_task_id": task_id, "reason": "Kiểm tra tiến độ tiếp nhận sửa máy"})
            return {"provider": "mock", "model": "mock-deterministic", "summary": f"Đã tạo/cập nhật {task_id}", "in_tokens": 0, "out_tokens": 0}

        if ev_type == "FOLLOWUP_CHECK":
            tid = str(ev0.get("RefTaskId") or pl.get("refTaskId") or f"T-{today}-{mc}-followup")
            shots_res = executor("sql_read_query", {"query_name": "recent_shots", "params": {"machine_code": mc, "limit": 10}})
            rows = shots_res.get("rows") or []
            total_recent = sum(int(r.get("ShotDelta") or 1) for r in rows)
            if total_recent >= 5:
                old = executor("read_memory_file", {"relative_path": f"tasks/{tid}.md"}).get("content") or ""
                if old:
                    md = old.replace("`open`", "`monitoring`").rstrip() + f"\n- Follow-up xác nhận {total_recent} shot chạy đều -> chuyển `monitoring`.\n"
                else:
                    md = f"# Task {tid} — Máy {mc}\n\n- Trạng thái: `monitoring`\n- Máy: `[[{mc}]]`\n- Follow-up xác nhận {total_recent} shot đều -> chuyển `monitoring`.\n"
                executor(
                    "upsert_task",
                    {
                        "task_id": tid,
                        "machine_code": mc,
                        "title": f"{mc}: Đã chạy ổn định ({total_recent} shot)",
                        "status": "monitoring",
                        "severity": "INFO",
                        "summary": f"Follow-up đối chiếu dbo.Shot ghi nhận {total_recent} shot chạy đều -> theo dõi 24h.",
                        "markdown_content": md,
                    },
                )
            else:
                executor(
                    "publish_outbox",
                    {
                        "kind": "ALERT",
                        "severity": "HIGH",
                        "title": f"Follow-up: máy {mc} vẫn chưa ra shot",
                        "body_md": f"Kiểm tra lại theo hẹn giờ cho {tid}: dbo.Shot ghi nhận {total_recent} shot. Cần kiểm tra trực tiếp máy/cảm biến.",
                        "dedup_key": f"FU_ALERT:{tid}",
                        "machine_code": mc,
                        "ref_task_id": tid,
                    },
                )
            return {"provider": "mock", "model": "mock-deterministic", "summary": f"Follow-up xong ({total_recent} shots)", "in_tokens": 0, "out_tokens": 0}

        if ev_type == "SHIFT_NOTE":
            executor("append_daily_note", {"text": f"[Ghi chú ca - {ev0.get('ActorName')}]{' [' + mc + ']' if mc else ''}: {pl.get('note')}"})
            return {"provider": "mock", "model": "mock-deterministic", "summary": "Đã lưu ghi chú ca", "in_tokens": 0, "out_tokens": 0}

        if ev_type == "AGENT_FEEDBACK":
            executor(
                "append_daily_note",
                {
                    "kind": "user_feedback",
                    "actor": ev0.get("ActorName") or "Xuong",
                    "machine_code": mc or None,
                    "text": str(pl.get("feedback") or ""),
                },
            )
            return {"provider": "mock", "model": "mock-deterministic", "summary": "Đã ghi nhận góp ý sửa sai vào notes/users/", "in_tokens": 0, "out_tokens": 0}

        if ev_type == "SHIFT_HANDOVER":
            m_now = executor("sql_read_query", {"query_name": "machines_now"})
            m_rows = m_now.get("rows") or []
            running = sum(1 for r in m_rows if int(r.get("Status") or 0) == 1)
            stopped = [r for r in m_rows if int(r.get("Status") or 0) in (2, 3)]
            metrics = executor("sql_read_query", {"query_name": "shift_metrics"})
            tot_shots = sum(int(r.get("Shots") or 0) for r in (metrics.get("rows") or []))
            tot_parts = sum(int(r.get("TotalParts") or 0) for r in (metrics.get("rows") or []))
            open_tasks = ctx.get("open_tasks") or []
            day_str = datetime.now().strftime("%d/%m/%Y %H:%M")
            kakao = (
                f"[GIAO CA - {day_str}]\n"
                f"1. TONG QUAN XUONG:\n"
                f"- May chay/tong: {running}/{len(m_rows)} | May dang dung/loi: {len(stopped)}\n"
                f"- Tong shot ca (SQL): {tot_shots:,} | San pham: {tot_parts:,}\n\n"
                f"2. TASK SU CO DANG THEO DOI ({len(open_tasks)}):\n"
                + ("\n".join(f"- {t}" for t in open_tasks[:8]) if open_tasks else "- Khong co su co ton dong.")
                + "\n\n3. LUU Y CA TIEP THEO:\n- Kiem tra cac may dang dung va doi chieu shot sau sua chua."
            )
            body_md = f"## Biên bản bàn giao ca ({day_str})\n\n" + kakao
            executor(
                "publish_outbox",
                {
                    "kind": "SHIFT_HANDOVER",
                    "severity": "INFO",
                    "title": f"Biên bản giao ca {datetime.now().strftime('%d/%m/%Y %H:%M')}",
                    "body_md": body_md,
                    "kakao_text": kakao,
                    "shift_date": datetime.now().strftime("%Y-%m-%d"),
                },
            )
            return {"provider": "mock", "model": "mock-deterministic", "summary": "Đã xuất bản nháp bàn giao ca", "in_tokens": 0, "out_tokens": 0}

        if ev_type in ("MICRO_STOP_CLUSTER", "IO_OFFLINE"):
            executor(
                "publish_outbox",
                {
                    "kind": "ALERT",
                    "severity": "HIGH" if ev_type == "IO_OFFLINE" else "WARN",
                    "title": f"{'Mất kết nối cụm I/O' if ev_type == 'IO_OFFLINE' else 'Cụm dừng ngắn bất thường'} {mc}",
                    "body_md": json.dumps(pl, ensure_ascii=False),
                    "dedup_key": ev0.get("DedupKey"),
                    "machine_code": mc or None,
                },
            )
            return {"provider": "mock", "model": "mock-deterministic", "summary": f"Đã phát cảnh báo {ev_type}", "in_tokens": 0, "out_tokens": 0}

        return {"provider": "mock", "model": "mock-deterministic", "summary": f"Đã xử lý {ev_type}", "in_tokens": 0, "out_tokens": 0}
