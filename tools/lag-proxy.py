#!/usr/bin/env python3
"""Relay a local port to the game server with added ping.

  tools/lag-proxy.py 450 [host:port]      default server 127.0.0.1:2006
  GOOSE_HOST=127.0.0.1 GOOSE_PORT=2007 ./run.sh

Type a new ping in ms and press Enter to change it while playing.
"""
import asyncio
import sys

LISTEN_PORT = 2007
ping = float(sys.argv[1]) if len(sys.argv) > 1 else 450
host, _, port = (sys.argv[2] if len(sys.argv) > 2 else "127.0.0.1:2006").partition(":")


async def relay(reader, writer):
    loop = asyncio.get_running_loop()
    queue = asyncio.Queue()

    async def deliver():
        while True:
            due, data = await queue.get()
            await asyncio.sleep(max(0, due - loop.time()))
            if not data:
                return
            writer.write(data)
            await writer.drain()

    async def receive():
        try:
            while data := await reader.read(65536):
                queue.put_nowait((loop.time() + ping / 2000, data))
        except ConnectionError:
            pass
        queue.put_nowait((loop.time() + ping / 2000, b""))

    try:
        await asyncio.gather(receive(), deliver())
    except ConnectionError:
        pass
    finally:
        writer.close()


async def connect(client_reader, client_writer):
    try:
        server_reader, server_writer = await asyncio.open_connection(host, int(port or 2006))
    except OSError as error:
        print(f"cannot reach {host}: {error}", flush=True)
        client_writer.close()
        return
    print("client connected", flush=True)
    await asyncio.gather(relay(client_reader, server_writer), relay(server_reader, client_writer))
    print("client disconnected", flush=True)


def read_ping():
    global ping
    line = sys.stdin.readline()
    if not line:
        asyncio.get_running_loop().remove_reader(sys.stdin)
        return
    try:
        ping = max(0, float(line))
        print(f"ping is now +{ping:g} ms", flush=True)
    except ValueError:
        print("type a number of milliseconds", flush=True)


async def main():
    server = await asyncio.start_server(connect, "127.0.0.1", LISTEN_PORT)
    if sys.stdin.isatty():
        asyncio.get_running_loop().add_reader(sys.stdin, read_ping)
    print(f"127.0.0.1:{LISTEN_PORT} -> {host}:{port or 2006} with +{ping:g} ms ping", flush=True)
    async with server:
        await server.serve_forever()


try:
    asyncio.run(main())
except KeyboardInterrupt:
    pass
