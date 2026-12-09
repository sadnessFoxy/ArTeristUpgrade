import os
import time
from collections import defaultdict, deque
from contextlib import asynccontextmanager
from typing import Annotated, Literal, Optional

import psycopg
from fastapi import FastAPI, HTTPException, Query, Request
from psycopg.rows import dict_row
from pydantic import BaseModel, Field


# Classic boards keep the names the first demo used. Sprint stores the finish time in
# milliseconds (lower is better); the other boards store points (higher is better).
Board = Literal[
    "2d-easy", "2d-normal", "2d-hard", "ar-easy", "ar-normal", "ar-hard",
    "2d-sprint", "ar-sprint", "2d-puzzle", "ar-puzzle",
]
PlayerId = Annotated[str, Field(pattern=r"^[a-f0-9]{32}$")]

MIN_SPRINT_MS = 15_000          # 40 lines faster than this is not a real run
SUBMITS_PER_MINUTE = 20         # per player, and 3x that per address


def lower_is_better(board: str) -> bool:
    return board.endswith("-sprint")


def connect():
    return psycopg.connect(os.environ["DATABASE_URL"], connect_timeout=5, row_factory=dict_row)


@asynccontextmanager
async def lifespan(_app):
    with connect() as db:
        db.execute("""
            CREATE TABLE IF NOT EXISTS leaderboard (
                board text NOT NULL,
                player_id varchar(32) NOT NULL,
                score integer NOT NULL CHECK (score BETWEEN 0 AND 10000000),
                updated_at timestamptz NOT NULL DEFAULT now(),
                PRIMARY KEY (board, player_id)
            )
        """)
        db.execute("""
            CREATE INDEX IF NOT EXISTS leaderboard_rank
            ON leaderboard (board, score DESC, updated_at, player_id)
        """)
    yield


app = FastAPI(title="AR Tetris Leaderboard", version="1.1", lifespan=lifespan)


class ScoreSubmission(BaseModel):
    board: Board
    player_id: PlayerId
    score: Annotated[int, Field(strict=True, ge=0, le=10_000_000)]


class ScoreReceipt(BaseModel):
    best_score: int
    rank: int


class Entry(BaseModel):
    rank: int
    name: str
    score: int
    me: bool = False


class Leaderboard(BaseModel):
    entries: list[Entry]
    me: Optional[Entry] = None


# ---------- rate limit (in memory: one instance is enough for this game) ----------

_recent: dict[str, deque] = defaultdict(deque)


def _allow(key: str, limit: int) -> bool:
    now = time.monotonic()
    if len(_recent) > 10_000:  # forget players who have been quiet for a minute
        for old in [k for k, hits in _recent.items() if not hits or now - hits[-1] > 60]:
            del _recent[old]
    hits = _recent[key]
    while hits and now - hits[0] > 60:
        hits.popleft()
    if len(hits) >= limit:
        return False
    hits.append(now)
    return True


def _client_address(request: Request) -> str:
    forwarded = request.headers.get("x-forwarded-for", "")
    return forwarded.split(",")[0].strip() or (request.client.host if request.client else "unknown")


# ---------- queries ----------

def _order(board: str) -> str:
    return "score ASC" if lower_is_better(board) else "score DESC"


def _ranked(board: str) -> str:
    # Every row of the board with its place; ties go to whoever got there first.
    return f"""
        SELECT player_id, score,
               ROW_NUMBER() OVER (ORDER BY {_order(board)}, updated_at, player_id) AS rank
        FROM leaderboard WHERE board = %s
    """


def _name(player_id: str) -> str:
    return "Player-" + player_id[:6].upper()


@app.get("/health")
def health():
    try:
        with connect() as db:
            db.execute("SELECT 1 FROM leaderboard LIMIT 1")
    except psycopg.Error as error:
        raise HTTPException(503, "Database unavailable") from error
    return {"status": "ok"}


@app.post("/v1/scores")
def submit_score(run: ScoreSubmission, request: Request) -> ScoreReceipt:
    if not _allow("player:" + run.player_id, SUBMITS_PER_MINUTE) or \
            not _allow("ip:" + _client_address(request), SUBMITS_PER_MINUTE * 3):
        raise HTTPException(429, "Too many scores, try again later")
    if lower_is_better(run.board) and run.score < MIN_SPRINT_MS:
        raise HTTPException(422, "Sprint time is not possible")

    better = "EXCLUDED.score < leaderboard.score" if lower_is_better(run.board) else "EXCLUDED.score > leaderboard.score"
    with connect() as db:
        db.execute(f"""
            INSERT INTO leaderboard (board, player_id, score)
            VALUES (%s, %s, %s)
            ON CONFLICT (board, player_id) DO UPDATE
            SET score = EXCLUDED.score, updated_at = now()
            WHERE {better}
        """, (run.board, run.player_id, run.score))
        mine = db.execute(f"SELECT score, rank FROM ({_ranked(run.board)}) r WHERE player_id = %s",
                          (run.board, run.player_id)).fetchone()
    return ScoreReceipt(best_score=mine["score"], rank=mine["rank"])


@app.get("/v1/leaderboard")
def get_leaderboard(board: Board, limit: Annotated[int, Query(ge=1, le=20)] = 5,
                    player_id: Annotated[Optional[str], Query(pattern=r"^[a-f0-9]{32}$")] = None) -> Leaderboard:
    with connect() as db:
        rows = db.execute(f"SELECT player_id, score, rank FROM ({_ranked(board)}) r ORDER BY rank LIMIT %s",
                          (board, limit)).fetchall()
        mine = None
        if player_id:
            mine = db.execute(f"SELECT player_id, score, rank FROM ({_ranked(board)}) r WHERE player_id = %s",
                              (board, player_id)).fetchone()

    def entry(row) -> Entry:
        return Entry(rank=row["rank"], name=_name(row["player_id"]), score=row["score"],
                     me=row["player_id"] == player_id)

    return Leaderboard(entries=[entry(row) for row in rows], me=entry(mine) if mine else None)
