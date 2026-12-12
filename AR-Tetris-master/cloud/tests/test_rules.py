# Pure rules that need no database.
import pytest

import app as server


@pytest.mark.parametrize("name", ["Thanh Tú", "Đức Anh", "Nam_99", "a.b", "Quang Huỳnh"])
def test_good_names(name):
    assert server.name_problem(server.normalize_name(name)) == ""


@pytest.mark.parametrize("name, reason", [
    ("ab", "length"),
    ("a" * 17, "length"),
    ("小明小明", "chars"),
    ("tú!", "chars"),
    ("Player 1234", "reserved"),
    ("admin", "reserved"),
    ("the_Admin", "reserved"),
    ("ARTetris fan", "reserved"),
    ("fuck you", "reserved"),
    ("đụ má", "reserved"),
])
def test_bad_names(name, reason):
    assert server.name_problem(server.normalize_name(name)) == reason


def test_accented_words_that_look_like_banned_ones_are_allowed():
    assert server.name_problem("Các Lớn") == ""


def test_normalize_joins_spaces():
    assert server.normalize_name("  Đức   Anh ") == "Đức Anh"


def test_name_key_ignores_case():
    assert server.name_key("Đức ANH") == server.name_key("đức anh")


def test_sprint_board_is_lower_is_better():
    assert server.lower_is_better("2d-sprint")
    assert not server.lower_is_better("2d-easy")


def test_recovery_code_format():
    assert server.format_code("ABCDEFGHJKMN") == "ABCD-EFGH-JKMN"
    assert server.clean_code(" abcd-efgh jkmn ") == "ABCDEFGHJKMN"


def test_recovery_alphabet_has_no_look_alikes():
    for ch in "IO01":
        assert ch not in server.CODE_ALPHABET
    assert len(set(server.CODE_ALPHABET)) == 32
