import struct
import json

def read_glb(filepath):
    with open(filepath, 'rb') as f:
        magic, version, length = struct.unpack('<4sII', f.read(12))
        assert magic == b'glTF', f"Invalid magic: {magic}"
        
        # Read chunks
        chunks = []
        while f.tell() < length:
            chunk_header = f.read(8)
            if not chunk_header or len(chunk_header) < 8:
                break
            chunk_len, chunk_type = struct.unpack('<II', chunk_header)
            chunk_data = f.read(chunk_len)
            chunks.append((chunk_type, chunk_data))
            
    json_chunk = None
    bin_chunk = None
    for c_type, c_data in chunks:
        if c_type == 0x4E4F534A: # JSON
            json_chunk = json.loads(c_data.decode('utf-8'))
        elif c_type == 0x004E4942: # BIN
            bin_chunk = c_data
            
    return json_chunk, bin_chunk

def write_glb(filepath, json_obj, bin_data):
    json_bytes = json.dumps(json_obj, ensure_ascii=False, separators=(',', ':')).encode('utf-8')
    # JSON chunk must be padded with spaces (0x20) to 4-byte boundary
    json_padding = (4 - (len(json_bytes) % 4)) % 4
    json_bytes += b' ' * json_padding
    
    # BIN chunk must be padded with zeroes (0x00) to 4-byte boundary
    bin_padding = (4 - (len(bin_data) % 4)) % 4
    bin_data_padded = bin_data + (b'\x00' * bin_padding)
    
    total_length = 12 + 8 + len(json_bytes) + 8 + len(bin_data_padded)
    
    with open(filepath, 'wb') as f:
        # Header
        f.write(struct.pack('<4sII', b'glTF', 2, total_length))
        # JSON Chunk
        f.write(struct.pack('<II', len(json_bytes), 0x4E4F534A))
        f.write(json_bytes)
        # BIN Chunk
        f.write(struct.pack('<II', len(bin_data_padded), 0x004E4942))
        f.write(bin_data_padded)
