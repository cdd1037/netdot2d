"""Read the runner's binary RGB capture without third-party dependencies."""
def ppm_pixels(path, width, height):
    prefix = f"P6\n{width} {height}\n255\n".encode()
    data = path.read_bytes()
    assert data.startswith(prefix), path
    assert len(data) == len(prefix) + width * height * 3, path

    def pixel(x, y):
        assert 0 <= x < width and 0 <= y < height, (x, y)
        offset = len(prefix) + (y * width + x) * 3
        return tuple(data[offset:offset + 3])

    return pixel
