# -*- coding: utf-8 -*-
"""Hàng đợi và lịch sử hỏi đáp Trợ lý AI (dbo.AgentChat) cho MesAgent."""
from __future__ import annotations

import json
from typing import Any

import pyodbc

from .db_queries import _rows_to_dicts


class ChatDbMixin:
    # ------------------------------------------------------------------ AgentChat (Hỏi đáp Trợ lý AI)
    def reclaim_stale_chat(self, max_retries: int = 2) -> int:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentChat "
                "SET Status = CASE WHEN RetryCount + 1 > ? THEN 'ERROR' ELSE 'PENDING' END, "
                "    RetryCount = RetryCount + 1, LockedUntil = NULL, "
                "    ErrorText = CASE WHEN RetryCount + 1 > ? THEN N'Quá thời gian xử lý câu hỏi' ELSE ErrorText END, "
                "    AnsweredAt = CASE WHEN RetryCount + 1 > ? THEN SYSDATETIME() ELSE AnsweredAt END "
                "WHERE Status = 'RUNNING' AND LockedUntil IS NOT NULL AND LockedUntil < SYSDATETIME()",
                (int(max_retries), int(max_retries), int(max_retries)),
            )
            cnt = int(cur.rowcount or 0)
            cn.commit()
            return cnt

    def claim_next_chat(self, lease_sec: int = 120) -> dict[str, Any] | None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "WITH next_q AS ("
                "  SELECT TOP (1) Id FROM dbo.AgentChat WITH (READPAST, UPDLOCK, ROWLOCK) "
                "  WHERE Status = 'PENDING' ORDER BY CreatedAt ASC, Id ASC"
                ") "
                "UPDATE c SET Status = 'RUNNING', LockedUntil = DATEADD(second, ?, SYSDATETIME()) "
                "OUTPUT INSERTED.Id, INSERTED.ThreadId, INSERTED.UserName, INSERTED.UserRole, "
                "       INSERTED.Question, INSERTED.PageCtx, INSERTED.CreatedAt "
                "FROM dbo.AgentChat c JOIN next_q n ON n.Id = c.Id",
                (max(30, int(lease_sec)),),
            )
            rows = _rows_to_dicts(cur)
            cn.commit()
            if not rows:
                return None
            rows[0]["ThreadId"] = str(rows[0]["ThreadId"])
            return rows[0]

    def get_chat_thread_history(
        self, thread_id: str, user_name: str, before_id: int, limit: int = 6
    ) -> list[dict[str, Any]]:
        lim = max(1, min(10, int(limit)))
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                f"SELECT TOP ({lim}) Id, Question, Answer, CreatedAt "
                "FROM dbo.AgentChat "
                "WHERE ThreadId = ? AND UserName = ? AND Id < ? AND Status = 'DONE' AND Answer IS NOT NULL "
                "ORDER BY Id DESC",
                (str(thread_id), str(user_name), int(before_id)),
            )
            rows = _rows_to_dicts(cur)
            rows.reverse()
            return rows

    def finish_chat(self, chat_id: int, answer: str, tokens_in: int, tokens_out: int) -> None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentChat "
                "SET Status = 'DONE', Answer = ?, TokensIn = ?, TokensOut = ?, "
                "    ErrorText = NULL, LockedUntil = NULL, AnsweredAt = SYSDATETIME() "
                "WHERE Id = ?",
                (answer, max(0, int(tokens_in)), max(0, int(tokens_out)), int(chat_id)),
            )
            cn.commit()

    def fail_chat(self, chat_id: int, error_text: str, answer: str | None = None) -> None:
        with self.connect() as cn:
            cur = cn.cursor()
            cur.execute(
                "UPDATE dbo.AgentChat "
                "SET Status = 'ERROR', Answer = ?, ErrorText = ?, LockedUntil = NULL, AnsweredAt = SYSDATETIME() "
                "WHERE Id = ?",
                (answer, (error_text or "")[:500], int(chat_id)),
            )
            cn.commit()
