namespace Genbox.FastData.Generator.Python.Internal;

internal static class PythonRuntime
{
    // Builtins are aliased so a table named like a builtin, such as `len`, cannot shadow it. Every
    // helper tolerates redefinition, so several tables can share a module.
    // Converting a float32 NaN to a Python float quiets signaling NaNs, so float32 NaNs carry their
    // exact bits. Float64 values keep every bit natively.
    // Cython merges equal constants and 0.0 == -0.0, so negative zero is constructed at runtime.
    public const string Helpers = """
                                  from builtins import OverflowError as _fd_OverflowError, UnicodeEncodeError as _fd_UnicodeEncodeError, all as _fd_all, bytearray as _fd_bytearray, bytes as _fd_bytes, float as _fd_float
                                  from builtins import hasattr as _fd_hasattr, isinstance as _fd_isinstance, len as _fd_len, memoryview as _fd_memoryview, staticmethod as _fd_staticmethod, str as _fd_str, type as _fd_type
                                  from struct import Struct as _fd_Struct, error as _fd_struct_error, unpack as _fd_unpack

                                  _fd_f32_struct = _fd_Struct('<f')
                                  _fd_f64_struct = _fd_Struct('<d')
                                  _fd_u32_struct = _fd_Struct('<I')
                                  _fd_u64_struct = _fd_Struct('<Q')
                                  _fd_read16 = _fd_Struct('<H').unpack_from
                                  _fd_read32 = _fd_u32_struct.unpack_from
                                  _fd_read64 = _fd_u64_struct.unpack_from
                                  _fd_inf = _fd_float('inf')
                                  _fd_negative_zero = _fd_float('-0.0')

                                  class _fd_nan32(_fd_float):
                                      pass

                                  def _fd_f32(bits):
                                      value = _fd_f32_struct.unpack(_fd_u32_struct.pack(bits))[0]
                                      if value != value:
                                          value = _fd_nan32(value)
                                          value.bits = bits
                                      return value

                                  def _fd_bits32(value):
                                      if value != value and _fd_hasattr(value, 'bits'):
                                          return value.bits
                                      return _fd_u32_struct.unpack(_fd_f32_struct.pack(value))[0]

                                  def _fd_round32(value):
                                      if value != value:
                                          return value
                                      try:
                                          return _fd_f32_struct.unpack(_fd_f32_struct.pack(value))[0]
                                      except (_fd_OverflowError, _fd_struct_error):
                                          return _fd_inf if value > 0 else -_fd_inf

                                  def _fd_f64(bits):
                                      return _fd_f64_struct.unpack(_fd_u64_struct.pack(bits))[0]

                                  def _fd_bits64(value):
                                      return _fd_u64_struct.unpack(_fd_f64_struct.pack(value))[0]

                                  def _fd_tzcnt(value):
                                      return (value & -value).bit_length() - 1 if value else 64

                                  def _fd_units(text):
                                      data = text.encode('utf-16-le', 'surrogatepass')
                                      return _fd_unpack(f'<{_fd_len(data) // 2}H', data)

                                  def _fd_equals_at(text, offset, fragment):
                                      return text[offset:offset + _fd_len(fragment)] == fragment

                                  def _fd_equals_at_ignore_case(text, offset, fragment):
                                      return fragment.isascii() and text[offset:offset + _fd_len(fragment)].lower() == fragment.lower()
                                  """;
}