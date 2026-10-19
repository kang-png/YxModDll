"""Read PE icon resources without loading or executing the image."""
import struct


def resources(data):
    pe = struct.unpack_from('<I', data, 0x3c)[0]
    assert data[pe:pe + 4] == b'PE\0\0'
    count, optional_size = struct.unpack_from('<H', data, pe + 6)[0], struct.unpack_from('<H', data, pe + 20)[0]
    optional = pe + 24
    directory = optional + (112 if struct.unpack_from('<H', data, optional)[0] == 0x20b else 96)
    resource_rva = struct.unpack_from('<I', data, directory + 16)[0]
    sections = []
    for index in range(count):
        virtual_size, rva, raw_size, raw = struct.unpack_from('<IIII', data, optional + optional_size + index * 40 + 8)
        sections.append((rva, max(virtual_size, raw_size), raw))

    def offset(rva):
        for start, size, raw in sections:
            if start <= rva < start + size:
                return raw + rva - start
        raise ValueError('Resource RVA outside PE sections')

    root = offset(resource_rva)
    result = {}

    def walk(relative, path):
        named, numbered = struct.unpack_from('<HH', data, root + relative + 12)
        for index in range(named + numbered):
            name, target = struct.unpack_from('<II', data, root + relative + 16 + index * 8)
            if name & 0x80000000:
                at = root + (name & 0x7fffffff)
                length = struct.unpack_from('<H', data, at)[0]
                name = data[at + 2:at + 2 + length * 2].decode('utf-16le')
            key = path + (name,)
            if target & 0x80000000:
                walk(target & 0x7fffffff, key)
            else:
                rva, size = struct.unpack_from('<II', data, root + target)
                start = offset(rva)
                result[key] = data[start:start + size]
    walk(0, ())
    return result


def ico_frames(icon):
    reserved, kind, count = struct.unpack_from('<HHH', icon)
    assert reserved == 0 and kind == 1 and count > 0
    result = []
    for index in range(count):
        size, offset = struct.unpack_from('<II', icon, 6 + index * 16 + 8)
        assert offset + size <= len(icon)
        result.append(icon[offset:offset + size])
    return result


def assert_original_icon(image, icon):
    entries = resources(image)
    groups = [(key, value) for key, value in entries.items() if key[0] == 14]
    assert len(groups) == 1, 'Expected one application icon group'
    key, group = groups[0]
    count = struct.unpack_from('<H', group, 4)[0]
    frames = []
    for index in range(count):
        resource_id = struct.unpack_from('<H', group, 6 + index * 14 + 12)[0]
        frames.append(entries[(3, resource_id, key[2])])
    assert frames == ico_frames(icon), 'Application icon differs from the original Human Fall Flat icon'
