"""Train a small neural network on simulated Tetris runs. Requires NumPy."""

import json
from multiprocessing import Pool
from pathlib import Path
from random import Random

import numpy as np


# Cells (column, row) each standard shape spawns in and the point it turns around, read from
# Prefabs/Shapes. Like in the game, a run ends when the next shape has no room to spawn.
SHAPES = [
    (((3, 14), (4, 14), (5, 14), (3, 15)), (4, 14)),
    (((4, 14), (5, 14), (4, 15), (5, 15)), (4.5, 14.5)),
    (((4, 15), (5, 15), (5, 16), (6, 16)), (5, 15)),
    (((4, 15), (5, 15), (6, 15), (5, 16)), (5, 15)),
    (((3, 15), (4, 15), (5, 15), (6, 15)), (4, 15)),
    (((5, 15), (6, 15), (4, 16), (5, 16)), (5, 15)),
    (((3, 14), (4, 14), (5, 14), (5, 15)), (4, 14)),
]
# Same order as ShapeMovementController.Kicks.
KICKS = [(0, 0), (-1, 0), (1, 0), (0, 1), (-2, 0), (2, 0), (-1, 1), (1, 1), (0, 2)]
MAX_LIFT = 4
COLUMNS, ROWS = 10, 20
FULL_ROW = (1 << COLUMNS) - 1
HORIZON = 5
MAX_PIECES = 60


def rotations(shape):
    cells, (px, py) = shape
    turns = []
    for _ in range(4):
        turns.append(tuple((int(x), int(y)) for x, y in cells))
        cells = [(px + y - py, py - x + px) for x, y in cells]
    return turns


TURNS = [rotations(shape) for shape in SHAPES]


def fits(board, cells, dx, dy):
    for x, y in cells:
        x, y = x + dx, y + dy
        if not (0 <= x < COLUMNS and 0 <= y < ROWS) or board[y] >> x & 1:
            return False
    return True


def placements(board, turns):
    """Boards the player can reach by sliding and turning the shape at the top, then dropping it."""
    if not fits(board, turns[0], 0, 0):
        return []
    start = (0, 0, 0)  # turn, columns moved, rows lifted
    seen, queue, landed = {start}, [start], {}
    while queue:
        turn, dx, lift = queue.pop()
        cells = turns[turn]
        dy = lift
        while fits(board, cells, dx, dy - 1):
            dy -= 1
        landed[tuple(sorted((x + dx, y + dy) for x, y in cells))] = None

        steps = [(turn, dx + side, lift) for side in (-1, 1) if fits(board, cells, dx + side, lift)]
        turned = (turn + 1) % 4
        for kx, ky in KICKS:
            if lift + ky <= MAX_LIFT and fits(board, turns[turned], dx + kx, lift + ky):
                steps.append((turned, dx + kx, lift + ky))
                break
        for step in steps:
            if step not in seen:
                seen.add(step)
                queue.append(step)
    return list(landed)


def place(board, cells):
    placed = board.copy()
    for x, y in cells:
        placed[y] |= 1 << x
    kept = [row for row in placed if row != FULL_ROW]
    return kept + [0] * (ROWS - len(kept))


def features(board):
    columns = [sum(((row >> x) & 1) << y for y, row in enumerate(board)) for x in range(10)]
    heights = [col.bit_length() for col in columns]
    holes = [height - col.bit_count() for height, col in zip(heights, columns)]
    return np.array([*heights, *holes], dtype=np.float32) / 20


def untidiness(board):
    values = features(board) * 20
    heights, holes = values[:10], values[10:]
    return float(heights.sum() + 6 * holes.sum() + np.abs(np.diff(heights)).sum())


class Player:
    """Careful on a random share of moves; careless moves are random or pile up around one column."""

    def __init__(self, rng):
        self.rng = rng
        self.skill = rng.uniform(0, 0.9)
        self.tower = rng.random() < 0.35
        self.column = rng.uniform(0, COLUMNS - 1)

    def play(self, board, moves):
        rng = self.rng
        if rng.random() < self.skill:
            options = rng.sample(moves, min(12, len(moves)))
            return min((place(board, cells) for cells in options), key=untidiness)
        if self.tower:
            options = rng.sample(moves, min(6, len(moves)))
            return place(board, min(options, key=lambda cells: abs(sum(x for x, _ in cells) / 4 - self.column)))
        return place(board, rng.choice(moves))


def deal(rng, bag):
    if not bag:
        bag.extend(TURNS)
        rng.shuffle(bag)
    return bag.pop()


def loses_soon(board, rng):
    player, bag = Player(rng), []
    for _ in range(HORIZON):
        moves = placements(board, deal(rng, bag))
        if not moves:
            return True
        board = player.play(board, moves)
    return False


def game_samples(job):
    """Boards of one run. The label is the share of fresh players who lose within HORIZON shapes
    from that board, so it depends on the board and not on who built it."""
    seed, rollouts = job
    rng = Random(seed)
    board, bag, player, data = [0] * ROWS, [], Player(rng), []
    for _ in range(MAX_PIECES):
        data.append((features(board), sum(loses_soon(board, rng) for _ in range(rollouts)) / rollouts))
        moves = placements(board, deal(rng, bag))
        if not moves:
            break
        board = player.play(board, moves)
    return data


def samples(seed, games, rollouts):
    with Pool() as pool:
        runs = pool.map(game_samples, [(seed * 100_000 + game, rollouts) for game in range(games)], chunksize=8)
    data = [sample for run in runs for sample in run]
    return np.stack([x for x, _ in data]), np.array([[y] for _, y in data], dtype=np.float32)


def sigmoid(x):
    return 1 / (1 + np.exp(-np.clip(x, -35, 35)))


def forward(x, weights, biases):
    h1 = np.maximum(0, x @ weights[0] + biases[0])
    h2 = np.maximum(0, h1 @ weights[1] + biases[1])
    return h1, h2, sigmoid(h2 @ weights[2] + biases[2])


def main():
    x, y = samples(29, 1300, rollouts=8)
    test_x, test_y = samples(104, 300, rollouts=40)
    rng = np.random.default_rng(104)
    dims = [20, 24, 12, 1]
    weights = [rng.normal(0, (2 / incoming)**0.5, (incoming, outgoing)).astype(np.float32)
               for incoming, outgoing in zip(dims[:-1], dims[1:])]
    biases = [np.zeros(size, dtype=np.float32) for size in dims[1:]]
    for epoch in range(85):
        for ids in np.array_split(rng.permutation(len(x)), max(1, len(x) // 128)):
            inputs, labels = x[ids], y[ids]
            h1, h2, prediction = forward(inputs, weights, biases)
            d3 = (prediction - labels) / len(ids)
            d2 = (d3 @ weights[2].T) * (h2 > 0)
            d1 = (d2 @ weights[1].T) * (h1 > 0)
            for i, (activation, delta) in enumerate(zip((inputs, h1, h2), (d1, d2, d3))):
                rate = 0.12 if epoch < 50 else 0.05
                weights[i] -= rate * (activation.T @ delta)
                biases[i] -= rate * delta.sum(axis=0)

    _, _, scores = forward(test_x, weights, biases)
    predicted = scores >= 0.5
    positive = test_y >= 0.5  # at least half of the players lose
    accuracy = (predicted == positive).mean()
    recall = predicted[positive].mean()
    specificity = (~predicted[~positive]).mean()
    metrics = {
        "test_share_at_risk": round(float(positive.mean()), 4),
        "training_boards": len(x), "test_boards": len(test_x),
        "synthetic_accuracy": round(float(accuracy), 4),
        "synthetic_recall": round(float(recall), 4),
        "synthetic_specificity": round(float(specificity), 4),
        "synthetic_mean_error": round(float(np.abs(scores - test_y).mean()), 4),
    }
    model = {"layers": [
        {"weights": weights[i].T.flatten().tolist(), "biases": biases[i].tolist()}
        for i in range(3)
    ], "metrics": metrics}
    project = Path(__file__).resolve().parent.parent
    target = project / "Assets" / "Tetris Template" / "Resources" / "BoardRiskModel.json"
    target.write_text(json.dumps(model, separators=(",", ":")) + "\n", encoding="utf-8")
    print(json.dumps(metrics))


if __name__ == "__main__":
    main()
