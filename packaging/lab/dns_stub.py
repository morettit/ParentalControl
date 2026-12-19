#!/usr/bin/env python3
"""Minimal DNS forwarder for the ParentalControl labs (phase F0).

It stands in for the filter of the protection while the redirection mechanisms are checked:
- the canary names get NXDOMAIN, as the real proxy answers them;
- the probe name gets a fixed address, so a test can tell that a query reached this server;
- every other query goes to the upstream server and its answer comes back unchanged.

Standard library only: it runs unchanged on the Linux lab, in containers and on macOS runners.
"""
import argparse
import socket
import socketserver
import struct
import sys
import threading
import time

CANARIES = {"use-application-dns.net", "mask.icloud.com", "mask-h2.icloud.com"}
PROBE = "probe.parentalcontrol.test"
PROBE_A = socket.inet_pton(socket.AF_INET, "192.0.2.53")
PROBE_AAAA = socket.inet_pton(socket.AF_INET6, "2001:db8::53")
TYPE_A, TYPE_AAAA = 1, 28
NXDOMAIN, SERVFAIL = 3, 2

_log_lock = threading.Lock()


def parse_question(message):
    """Returns the name, the type and the end offset of the first question."""
    labels, offset = [], 12
    while True:
        length = message[offset]
        offset += 1
        if length == 0:
            break
        labels.append(message[offset:offset + length].decode("ascii", "replace"))
        offset += length
    qtype, _ = struct.unpack("!HH", message[offset:offset + 4])
    return ".".join(labels).lower(), qtype, offset + 4


def build_reply(query, question_end, rcode, answers=()):
    ident, flags = struct.unpack("!HH", query[:4])
    # QR and RA set; opcode and RD copied from the query.
    reply_flags = 0x8000 | (flags & 0x7900) | 0x0080 | rcode
    message = struct.pack("!HHHHHH", ident, reply_flags, 1, len(answers), 0, 0) + query[12:question_end]
    for rtype, rdata in answers:
        message += struct.pack("!HHHIH", 0xC00C, rtype, 1, 60, len(rdata)) + rdata
    return message


def forward(query, upstream, attempts=2):
    # A second attempt covers a datagram lost on the way, as a stub resolver would.
    family = socket.AF_INET6 if ":" in upstream[0] else socket.AF_INET
    for _ in range(attempts):
        with socket.socket(family, socket.SOCK_DGRAM) as sock:
            sock.settimeout(2)
            try:
                sock.sendto(query, upstream)
                reply, _ = sock.recvfrom(65535)
                return reply
            except OSError:
                continue
    return None


def answer(server, query, client):
    try:
        name, qtype, end = parse_question(query)
    except (IndexError, struct.error):
        return None
    if name in CANARIES:
        action, reply = "canary-nxdomain", build_reply(query, end, NXDOMAIN)
    elif name == PROBE:
        records = {TYPE_A: [(TYPE_A, PROBE_A)], TYPE_AAAA: [(TYPE_AAAA, PROBE_AAAA)]}.get(qtype, [])
        action, reply = "probe", build_reply(query, end, 0, records)
    else:
        reply = forward(query, server.upstream)
        action = "forward" if reply else "forward-failed"
        reply = reply or build_reply(query, end, SERVFAIL)
    server.write_log(f"{server.transport} {client} {name} type={qtype} {action}")
    return reply


def receive_exactly(conn, size):
    data = b""
    while len(data) < size:
        chunk = conn.recv(size - len(data))
        if not chunk:
            raise ConnectionError("closed")
        data += chunk
    return data


class UdpHandler(socketserver.BaseRequestHandler):
    def handle(self):
        data, sock = self.request
        reply = answer(self.server, data, self.client_address[0])
        if reply:
            sock.sendto(reply, self.client_address)


class TcpHandler(socketserver.BaseRequestHandler):
    def handle(self):
        self.request.settimeout(5)
        try:
            length = struct.unpack("!H", receive_exactly(self.request, 2))[0]
            query = receive_exactly(self.request, length)
        except (OSError, struct.error):
            return
        reply = answer(self.server, query, self.client_address[0])
        if reply:
            self.request.sendall(struct.pack("!H", len(reply)) + reply)


def make_server(transport, address, port, upstream, write_log):
    family = socket.AF_INET6 if ":" in address else socket.AF_INET
    base = socketserver.ThreadingUDPServer if transport == "udp" else socketserver.ThreadingTCPServer
    handler = UdpHandler if transport == "udp" else TcpHandler
    server_class = type("LabServer", (base,), {"address_family": family, "allow_reuse_address": True, "daemon_threads": True})
    server = server_class((address, port), handler)
    server.upstream, server.transport, server.write_log = upstream, transport, write_log
    return server


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--listen", action="append", help="address to listen on (repeatable)")
    parser.add_argument("--port", type=int, default=5353)
    parser.add_argument("--upstream", default="1.1.1.1")
    parser.add_argument("--upstream-port", type=int, default=53)
    parser.add_argument("--log", help="file that receives one line per query")
    args = parser.parse_args()

    log_file = open(args.log, "a", encoding="utf-8") if args.log else None

    def write_log(line):
        stamped = f"{time.strftime('%H:%M:%S')} {line}"
        with _log_lock:
            print(stamped, flush=True)
            if log_file:
                log_file.write(stamped + "\n")
                log_file.flush()

    upstream = (args.upstream, args.upstream_port)
    servers = []
    for address in args.listen or ["127.0.0.1"]:
        for transport in ("udp", "tcp"):
            try:
                servers.append(make_server(transport, address, args.port, upstream, write_log))
            except OSError as error:
                write_log(f"cannot listen on {transport} {address}:{args.port}: {error}")
    if not servers:
        sys.exit(1)
    for server in servers:
        threading.Thread(target=server.serve_forever, daemon=True).start()
    write_log(f"ready on port {args.port} ({len(servers)} sockets), upstream {args.upstream}:{args.upstream_port}")
    try:
        while True:
            time.sleep(3600)
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
