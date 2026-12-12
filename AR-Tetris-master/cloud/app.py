import hashlib
import os
import re
import secrets
import time
import unicodedata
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
NAME_CHECKS_PER_MINUTE = 60     # per address
RENAMES_PER_MINUTE = 5          # per player
RECOVERY_CODES_PER_MINUTE = 5   # per player
RESTORES_PER_MINUTE = 10        # per address

# Recovery codes: 12 letters/digits without look-alikes (no I, O, 0, 1), about 60 bits.
CODE_ALPHABET = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"
CODE_LENGTH = 12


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
            CREATE TABLE IF NOT EXISTS players (
                player_id varchar(32) PRIMARY KEY,
                name text NOT NULL,
                name_key text NOT NULL UNIQUE,
                updated_at timestamptz NOT NULL DEFAULT now()
            )
        """)
        db.execute("""
            CREATE INDEX IF NOT EXISTS leaderboard_rank
            ON leaderboard (board, score DESC, updated_at, player_id)
        """)
        db.execute("""
            CREATE TABLE IF NOT EXISTS recovery (
                player_id varchar(32) PRIMARY KEY,
                code_hash char(64) NOT NULL UNIQUE,
                created_at timestamptz NOT NULL DEFAULT now()
            )
        """)
    yield


app = FastAPI(title="AR Tetris Leaderboard", version="1.3", lifespan=lifespan)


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


class NameChange(BaseModel):
    player_id: PlayerId
    name: Annotated[str, Field(max_length=64)]


class NameCheck(BaseModel):
    available: bool
    reason: str = ""            # "", "length", "chars", "reserved", "taken"
    name: str = ""


class RecoveryRequest(BaseModel):
    player_id: PlayerId


class RecoveryCode(BaseModel):
    code: str                   # shown as XXXX-XXXX-XXXX


class RestoreRequest(BaseModel):
    code: Annotated[str, Field(max_length=32)]


class BoardScore(BaseModel):
    board: str
    score: int


class Restored(BaseModel):
    player_id: str
    name: Optional[str] = None  # None when the player never picked one
    scores: list[BoardScore]


# ---------- player names ----------

NAME_MIN, NAME_MAX = 3, 16
RESERVED = ("player", "admin", "artetris", "moderator", "system")
# Whole words, compared with their accents so "Lớn" or "Các" stay allowed.
BANNED_WORDS = {"lồn", "cặc", "buồi", "đụ", "địt", "đéo", "djt", "dcm", "dmm", "vcl", "vkl", "clm",
                "fuck", "shit", "bitch", "cunt", "dick", "pussy", "nigga", "nigger"}
BANNED_PARTS = ("fuck", "shit", "bitch", "cunt", "nigg", "ditme", "dcm", "vcl", "vkl")


# Accents used in Vietnamese: grave, acute, circumflex, tilde, breve, hook, horn, dot below.
VIETNAMESE_MARKS = set("̛̣̀́̂̃̆̉")


def _allowed_char(ch: str) -> bool:
    # Latin letters with Vietnamese accents, digits, space, _ and . (all in the game's pixel font).
    if ch in " _.":
        return True
    base, *marks = unicodedata.normalize("NFD", ch)
    return (base.isascii() and base.isalnum() or base in "đĐ") and all(m in VIETNAMESE_MARKS for m in marks)


def normalize_name(raw: str) -> str:
    return re.sub(r"\s+", " ", unicodedata.normalize("NFC", raw)).strip()


def _plain(text: str) -> str:
    # Lower case without accents: "Đức Anh" -> "duc anh".
    text = unicodedata.normalize("NFD", text.casefold().replace("đ", "d"))
    return "".join(ch for ch in text if unicodedata.category(ch) != "Mn")


def name_problem(name: str) -> str:
    if not NAME_MIN <= len(name) <= NAME_MAX:
        return "length"
    if not all(_allowed_char(ch) for ch in name):
        return "chars"
    plain = _plain(name)
    joined = re.sub(r"[ _.]", "", plain)
    if joined.startswith(RESERVED) or any(word in joined for word in RESERVED[1:]):
        return "reserved"
    words = set(re.split(r"[ _.]+", name.casefold()))
    if words & BANNED_WORDS or any(part in joined for part in BANNED_PARTS):
        return "reserved"
    return ""


def name_key(name: str) -> str:
    return name.casefold()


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
    # Every row of the board with its place and the player's chosen name, if any;
    # ties go to whoever got there first.
    return f"""
        SELECT l.player_id, l.score, p.name,
               ROW_NUMBER() OVER (ORDER BY {_order(board)}, l.updated_at, l.player_id) AS rank
        FROM leaderboard l LEFT JOIN players p USING (player_id)
        WHERE l.board = %s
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
        rows = db.execute(f"SELECT player_id, score, name, rank FROM ({_ranked(board)}) r ORDER BY rank LIMIT %s",
                          (board, limit)).fetchall()
        mine = None
        if player_id:
            mine = db.execute(f"SELECT player_id, score, name, rank FROM ({_ranked(board)}) r WHERE player_id = %s",
                              (board, player_id)).fetchone()

    def entry(row) -> Entry:
        return Entry(rank=row["rank"], name=row["name"] or _name(row["player_id"]), score=row["score"],
                     me=row["player_id"] == player_id)

    return Leaderboard(entries=[entry(row) for row in rows], me=entry(mine) if mine else None)


@app.get("/v1/names/check")
def check_name(name: Annotated[str, Query(max_length=64)], request: Request,
               player_id: Annotated[Optional[str], Query(pattern=r"^[a-f0-9]{32}$")] = None) -> NameCheck:
    if not _allow("check:" + _client_address(request), NAME_CHECKS_PER_MINUTE):
        raise HTTPException(429, "Too many checks, try again later")
    name = normalize_name(name)
    problem = name_problem(name)
    if problem:
        return NameCheck(available=False, reason=problem, name=name)
    with connect() as db:
        owner = db.execute("SELECT player_id FROM players WHERE name_key = %s", (name_key(name),)).fetchone()
    taken = owner is not None and owner["player_id"] != player_id
    return NameCheck(available=not taken, reason="taken" if taken else "", name=name)


@app.put("/v1/players/name")
def set_name(change: NameChange, request: Request) -> NameCheck:
    if not _allow("rename:" + change.player_id, RENAMES_PER_MINUTE) or \
            not _allow("rename-ip:" + _client_address(request), RENAMES_PER_MINUTE * 3):
        raise HTTPException(429, "Too many name changes, try again later")
    name = normalize_name(change.name)
    problem = name_problem(name)
    if problem:
        raise HTTPException(422, problem)
    try:
        with connect() as db:
            db.execute("""
                INSERT INTO players (player_id, name, name_key) VALUES (%s, %s, %s)
                ON CONFLICT (player_id) DO UPDATE
                SET name = EXCLUDED.name, name_key = EXCLUDED.name_key, updated_at = now()
            """, (change.player_id, name, name_key(name)))
    except psycopg.errors.UniqueViolation as error:
        raise HTTPException(409, "taken") from error
    return NameCheck(available=True, name=name)


# ---------- recovery codes ----------

def _code_hash(code: str) -> str:
    return hashlib.sha256(code.encode("ascii")).hexdigest()


def clean_code(raw: str) -> str:
    # Accepts any case, spaces and dashes: "abcd-efgh-jkmn" -> "ABCDEFGHJKMN".
    return re.sub(r"[\s-]", "", raw).upper()


def format_code(code: str) -> str:
    return "-".join(code[i:i + 4] for i in range(0, len(code), 4))


@app.post("/v1/players/recovery")
def create_recovery_code(request_body: RecoveryRequest, request: Request) -> RecoveryCode:
    # A new code replaces the old one, so a code that leaked can be retired.
    player_id = request_body.player_id
    if not _allow("recovery:" + player_id, RECOVERY_CODES_PER_MINUTE) or \
            not _allow("recovery-ip:" + _client_address(request), RECOVERY_CODES_PER_MINUTE * 3):
        raise HTTPException(429, "Too many codes, try again later")
    code = "".join(secrets.choice(CODE_ALPHABET) for _ in range(CODE_LENGTH))
    with connect() as db:
        db.execute("""
            INSERT INTO recovery (player_id, code_hash) VALUES (%s, %s)
            ON CONFLICT (player_id) DO UPDATE SET code_hash = EXCLUDED.code_hash, created_at = now()
        """, (player_id, _code_hash(code)))
    return RecoveryCode(code=format_code(code))


@app.post("/v1/players/restore")
def restore_player(request_body: RestoreRequest, request: Request) -> Restored:
    if not _allow("restore-ip:" + _client_address(request), RESTORES_PER_MINUTE):
        raise HTTPException(429, "Too many tries, try again later")
    code = clean_code(request_body.code)
    if len(code) != CODE_LENGTH or any(ch not in CODE_ALPHABET for ch in code):
        raise HTTPException(422, "format")
    with connect() as db:
        owner = db.execute("SELECT player_id FROM recovery WHERE code_hash = %s", (_code_hash(code),)).fetchone()
        if owner is None:
            raise HTTPException(404, "unknown")
        player_id = owner["player_id"]
        player = db.execute("SELECT name FROM players WHERE player_id = %s", (player_id,)).fetchone()
        scores = db.execute("SELECT board, score FROM leaderboard WHERE player_id = %s ORDER BY board",
                            (player_id,)).fetchall()
    return Restored(player_id=player_id, name=player["name"] if player else None,
                    scores=[BoardScore(board=row["board"], score=row["score"]) for row in scores])
