# McpPlay: a thin seat client used for #2184

Forwards calls to a running `IC2.Server`; it decides nothing. Standard library only.

```bash
export IC2_SEAT_TOKEN_FILE=<file holding the seat token, outside the repository>
export IC2_MCP_LOG=<run dir>/calls.jsonl
export IC2_CAMPAIGN=<campaign id>
python3 tools/McpPlay/mcp.py call get_status
```

- `mcp.py`: `call`, `read`, `list`, `run` (JSON lines), `--fmt` (compact lists), and `siege` (the seat HTTP
  order `besiege-city`; #2184 needed it because `attack` could not besiege until
  [#2190](https://github.com/diegoami/imperial_conquest_2/issues/2190) was fixed).
- `brief.py`: the start-of-turn reads, printed as what changed.
- `goto.py <unit> <x> <y> <request_id>`: one `move_unit` along a shortest path. It ignores enemies.
  Set `IC2_MAP_CACHE` to the saved output of `mcp.py read ic2://campaign/<id>/map`.
- `replay.py <run dir> [--alter <seq>] [--stats <file>]`: replay and verify a recorded run from the opening.
  It reads `campaign.json` and `commands.jsonl`.

The host is started as in [docs/mcp-server.md](../../docs/mcp-server.md); the run and its report are in
[artifacts/mcp/t2184](../../artifacts/mcp/t2184/README.md).
