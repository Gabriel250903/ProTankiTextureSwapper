using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace TextureSwapper.Helpers.Utilities
{
    internal static class NativeSecurityInterop
    {
        private const string NativeDllName = "TextureSwapper.CoreNative.dll";

        [DllImport(
            NativeDllName,
            EntryPoint = "ts_verify_assembly_signature",
            CallingConvention = CallingConvention.Cdecl
        )]
        private static extern int NativeVerifyAssemblySignature(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string assemblyPath,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string sigPath
        );

        [DllImport(
            NativeDllName,
            EntryPoint = "ts_verify_license_signature",
            CallingConvention = CallingConvention.Cdecl
        )]
        private static extern int NativeVerifyLicenseSignature(
            byte[] messageUtf8,
            int messageLen,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string sigBase64
        );

        [DllImport(
            NativeDllName,
            EntryPoint = "ts_decrypt_asset",
            CallingConvention = CallingConvention.Cdecl
        )]
        private static extern int NativeDecryptAsset(
            byte[] payload,
            int payloadLen,
            byte[] key,
            int keyLen,
            byte[] outPlaintext,
            int outCapacity,
            out int outPlaintextLen
        );

        internal static bool VerifyAssemblySignature(string assemblyPath, string sigPath)
        {
            if (string.IsNullOrEmpty(assemblyPath) || string.IsNullOrEmpty(sigPath))
            {
                return false;
            }

            return NativeVerifyAssemblySignature(assemblyPath, sigPath) == 1;
        }

        internal static bool VerifyLicenseSignature(string message, string signatureBase64)
        {
            if (string.IsNullOrEmpty(message) || string.IsNullOrWhiteSpace(signatureBase64))
            {
                return false;
            }

            byte[] messageBytes = Encoding.UTF8.GetBytes(message);
            return NativeVerifyLicenseSignature(messageBytes, messageBytes.Length, signatureBase64)
                == 1;
        }

        internal static byte[] DecryptAsset(byte[] encryptedPayload, byte[] key)
        {
            int plaintextLen = encryptedPayload.Length - AssetCryptoHelper.HeaderSize;
            byte[] plaintext = new byte[plaintextLen];

            int ok = NativeDecryptAsset(
                encryptedPayload,
                encryptedPayload.Length,
                key,
                key.Length,
                plaintext,
                plaintext.Length,
                out int actualLen
            );

            if (ok != 1 || actualLen != plaintextLen)
            {
                throw new CryptographicException("Native asset decryption failed.");
            }

            return plaintext;
        }
    }
}
