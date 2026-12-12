# API tests against a real PostgreSQL (see conftest.py).
import app as server

A = "a" * 32
B = "b" * 32
C = "c" * 32


def submit(client, board, player, score):
    return client.post("/v1/scores", json={"board": board, "player_id": player, "score": score})


def board(client, name, player=None, limit=10):
    params = {"board": name, "limit": limit}
    if player:
        params["player_id"] = player
    response = client.get("/v1/leaderboard", params=params)
    assert response.status_code == 200
    return response.json()


# ---------- health ----------

def test_health(client):
    response = client.get("/health")
    assert response.status_code == 200
    assert response.json() == {"status": "ok"}


# ---------- scores ----------

def test_first_score_is_rank_one(client):
    response = submit(client, "2d-easy", A, 1500)
    assert response.status_code == 200
    assert response.json() == {"best_score": 1500, "rank": 1}


def test_only_a_better_score_replaces_the_best(client):
    submit(client, "2d-easy", A, 1500)
    assert submit(client, "2d-easy", A, 900).json()["best_score"] == 1500
    assert submit(client, "2d-easy", A, 2000).json()["best_score"] == 2000


def test_higher_score_ranks_first(client):
    submit(client, "2d-easy", A, 500)
    assert submit(client, "2d-easy", B, 800).json()["rank"] == 1
    assert [e["score"] for e in board(client, "2d-easy")["entries"]] == [800, 500]


def test_tie_goes_to_who_got_there_first(client):
    submit(client, "2d-easy", A, 700)
    submit(client, "2d-easy", B, 700)
    entries = board(client, "2d-easy", player=A)["entries"]
    assert entries[0]["me"] and entries[0]["rank"] == 1


def test_sprint_lower_time_is_better(client):
    submit(client, "2d-sprint", A, 90_000)
    assert submit(client, "2d-sprint", A, 120_000).json()["best_score"] == 90_000
    assert submit(client, "2d-sprint", B, 60_000).json()["rank"] == 1


def test_impossible_sprint_time_is_rejected(client):
    assert submit(client, "2d-sprint", A, 14_999).status_code == 422


def test_boards_are_separate(client):
    submit(client, "2d-easy", A, 1000)
    submit(client, "ar-easy", A, 50)
    assert board(client, "ar-easy")["entries"][0]["score"] == 50


def test_bad_submissions_are_rejected(client):
    assert submit(client, "3d-easy", A, 10).status_code == 422
    assert submit(client, "2d-easy", "XYZ", 10).status_code == 422
    assert submit(client, "2d-easy", A, -1).status_code == 422
    assert submit(client, "2d-easy", A, 10_000_001).status_code == 422
    assert submit(client, "2d-easy", A, "100").status_code == 422  # strict int


def test_submit_rate_limit(client):
    for score in range(server.SUBMITS_PER_MINUTE):
        assert submit(client, "2d-easy", A, score + 1).status_code == 200
    assert submit(client, "2d-easy", A, 999).status_code == 429


# ---------- leaderboard ----------

def test_default_name_comes_from_the_id(client):
    submit(client, "2d-easy", "ab12cd" + "0" * 26, 10)
    assert board(client, "2d-easy")["entries"][0]["name"] == "Player-AB12CD"


def test_own_place_outside_the_top(client):
    submit(client, "2d-easy", A, 1)
    submit(client, "2d-easy", B, 2)
    submit(client, "2d-easy", C, 3)
    result = board(client, "2d-easy", player=A, limit=2)
    assert len(result["entries"]) == 2
    assert not any(e["me"] for e in result["entries"])
    assert result["me"]["rank"] == 3 and result["me"]["me"]


def test_no_own_row_without_a_score(client):
    submit(client, "2d-easy", A, 1)
    assert board(client, "2d-easy", player=B)["me"] is None


def test_limit_bounds(client):
    assert client.get("/v1/leaderboard", params={"board": "2d-easy", "limit": 0}).status_code == 422
    assert client.get("/v1/leaderboard", params={"board": "2d-easy", "limit": 21}).status_code == 422


# ---------- names ----------

def check(client, name, player=None):
    params = {"name": name}
    if player:
        params["player_id"] = player
    return client.get("/v1/names/check", params=params).json()


def rename(client, player, name):
    return client.put("/v1/players/name", json={"player_id": player, "name": name})


def test_name_shows_on_the_board(client):
    submit(client, "2d-easy", A, 10)
    assert rename(client, A, "  Đức   Anh ").json() == {"available": True, "reason": "", "name": "Đức Anh"}
    assert board(client, "2d-easy")["entries"][0]["name"] == "Đức Anh"


def test_taken_name_ignores_case(client):
    rename(client, A, "Tester")
    assert check(client, "tester", B) == {"available": False, "reason": "taken", "name": "tester"}
    assert rename(client, B, "TESTER").status_code == 409


def test_own_name_counts_as_available(client):
    rename(client, A, "Tester")
    assert check(client, "Tester", A)["available"]


def test_check_reports_the_rule_broken(client):
    assert check(client, "ab")["reason"] == "length"
    assert check(client, "admin123")["reason"] == "reserved"
    assert check(client, "a<b>c")["reason"] == "chars"


def test_bad_name_cannot_be_saved(client):
    assert rename(client, A, "ab").status_code == 422


def test_rename_frees_the_old_name(client):
    rename(client, A, "First")
    rename(client, A, "Second")
    assert check(client, "First", B)["available"]


def test_rename_rate_limit(client):
    for i in range(server.RENAMES_PER_MINUTE):
        assert rename(client, A, f"Name {i}").status_code == 200
    assert rename(client, A, "Name x").status_code == 429


# ---------- recovery codes ----------

def new_code(client, player):
    response = client.post("/v1/players/recovery", json={"player_id": player})
    assert response.status_code == 200
    return response.json()["code"]


def restore(client, code):
    return client.post("/v1/players/restore", json={"code": code})


def test_code_looks_like_xxxx_xxxx_xxxx(client):
    code = new_code(client, A)
    parts = code.split("-")
    assert [len(p) for p in parts] == [4, 4, 4]
    assert all(ch in server.CODE_ALPHABET for ch in "".join(parts))


def test_restore_returns_id_name_and_scores(client):
    submit(client, "2d-easy", A, 1500)
    submit(client, "ar-sprint", A, 80_000)
    rename(client, A, "Tester")
    body = restore(client, new_code(client, A)).json()
    assert body["player_id"] == A
    assert body["name"] == "Tester"
    assert body["scores"] == [{"board": "2d-easy", "score": 1500}, {"board": "ar-sprint", "score": 80_000}]


def test_restore_without_name_or_scores(client):
    body = restore(client, new_code(client, A)).json()
    assert body == {"player_id": A, "name": None, "scores": []}


def test_code_accepts_lower_case_and_no_dashes(client):
    code = new_code(client, A)
    assert restore(client, code.replace("-", " ").lower()).status_code == 200


def test_new_code_retires_the_old_one(client):
    old = new_code(client, A)
    new = new_code(client, A)
    assert restore(client, old).status_code == 404
    assert restore(client, new).status_code == 200


def test_codes_are_per_player(client):
    code_a, code_b = new_code(client, A), new_code(client, B)
    assert code_a != code_b
    assert restore(client, code_b).json()["player_id"] == B


def test_unknown_and_malformed_codes(client):
    assert restore(client, "AAAA-AAAA-AAAA").status_code == 404
    assert restore(client, "AAAA-AAAA").status_code == 422
    assert restore(client, "IIII-OOOO-0000").status_code == 422


def test_code_needs_a_valid_player_id(client):
    assert client.post("/v1/players/recovery", json={"player_id": "nope"}).status_code == 422


def test_restore_rate_limit(client):
    for _ in range(server.RESTORES_PER_MINUTE):
        assert restore(client, "AAAA-AAAA-AAAA").status_code == 404
    assert restore(client, "AAAA-AAAA-AAAA").status_code == 429
