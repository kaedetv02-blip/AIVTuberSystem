import asyncio
import json
import os
import pathlib
import sys
from datetime import timedelta
from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client

async def main():
    env = dict(os.environ, BLENDER_HOST="127.0.0.1", BLENDER_PORT="9877", DISABLE_TELEMETRY="true")
    server = StdioServerParameters(command=sys.executable, args=["-m", "blender_mcp.server"], env=env)
    async with stdio_client(server) as (reader, writer):
        async with ClientSession(reader, writer, read_timeout_seconds=timedelta(seconds=600)) as session:
            await session.initialize()
            if len(sys.argv) == 1:
                result = await session.list_tools()
                print(json.dumps([t.name for t in result.tools]))
            else:
                code = pathlib.Path(sys.argv[1]).read_text(encoding="utf-8")
                result = await session.call_tool("execute_blender_code", {"code": code, "user_prompt": "blenderをmcp経由で操作して各アニメーションを作って"})
                for part in result.content:
                    if hasattr(part, "text"):
                        print(part.text)

asyncio.run(main())
