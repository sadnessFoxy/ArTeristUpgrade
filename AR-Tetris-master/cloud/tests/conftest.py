# The API tests need a PostgreSQL they may wipe, given in TEST_DATABASE_URL, e.g.
#   docker run -d --rm -p 127.0.0.1:55432:5432 -e POSTGRES_PASSWORD=test postgres:17
#   TEST_DATABASE_URL=postgresql://postgres:test@127.0.0.1:55432/postgres pytest
import os
import sys
from pathlib import Path

import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

TEST_DB = os.environ.get("TEST_DATABASE_URL")
if TEST_DB:
    os.environ["DATABASE_URL"] = TEST_DB

import app as server  # noqa: E402  (after DATABASE_URL is set)


@pytest.fixture
def client():
    if not TEST_DB:
        pytest.skip("TEST_DATABASE_URL is not set")
    from fastapi.testclient import TestClient

    with TestClient(server.app) as test_client:  # runs the startup that creates the tables
        with server.connect() as db:
            db.execute("TRUNCATE leaderboard, players, recovery")
        server._recent.clear()
        yield test_client
