"""Bound an SSH global-request; dedicated transport close removes every run-owned forward."""
import queue
import threading


def request_forward(client, timeout=15):
    result = queue.Queue(maxsize=1)
    def request():
        try:
            result.put((True, client.get_transport().request_port_forward('127.0.0.1', 0)))
        except Exception as error:
            result.put((False, error))
    thread = threading.Thread(target=request, daemon=True)
    thread.start()
    try:
        success, value = result.get(timeout=timeout)
    except queue.Empty:
        client.close()
        raise TimeoutError('NAS reverse forward deadline expired') from None
    if not success:
        raise value
    return value
