# AR Tetris

The Unity 6 demo includes a 2D and AR Android client, a Dockerized leaderboard
API, and an on-device neural network that estimates board risk in Classic.

- Open this directory with Unity `6000.5.8f1` and Android Build Support. Switch
  the build target to Android and select **AR Tetris → Build Demo APK**.
- Start the leaderboard locally with `docker compose up --build -d --wait`.
- See [DEMO.txt](DEMO.txt) for the Railway setup and [SUBMISSION.txt](SUBMISSION.txt)
  for a presentation script and pointers to the training and inference code.
