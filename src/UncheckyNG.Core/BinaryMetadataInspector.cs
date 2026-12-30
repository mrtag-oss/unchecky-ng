using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace UncheckyNG.Core;

/// <summary>
/// Inspects PE VersionInfo (CompanyName, ProductName, FileDescription, OriginalFilename)
/// and embedded Authenticode signer subject with fast file-stamp caching so renamed
/// executables can be identified regardless of their filename on disk.
/// </summary>
public static class BinaryMetadataInspector
{
    private const int MaxCacheEntries = 1024;
    private static readonly ConcurrentDictionary<string, BinaryMetadata> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> GenericFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "setup.exe", "install.exe", "installer.exe", "uninstall.exe", "uninstaller.exe",
        "launcher.exe", "update.exe", "updater.exe", "app.exe", "main.exe",
        "run.exe", "client.exe", "stub.exe", "downloader.exe", "bootstrap.exe"
    };

    private static readonly HashSet<string> GenericProductNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "setup", "installer", "install", "application", "launcher", "updater",
        "microsoft® windows® operating system", "microsoft windows operating system"
    };

    public static BinaryMetadata? Inspect(string imagePath, bool includeAuthenticode = true)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
            return null;

        try
        {
            var fi = new FileInfo(imagePath);
            if (!fi.Exists || fi.Length == 0)
                return null;

            var cacheKey = $"{imagePath}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}|{(includeAuthenticode ? '1' : '0')}";
            if (Cache.TryGetValue(cacheKey, out var cached))
                return cached;

            var fvi = FileVersionInfo.GetVersionInfo(imagePath);
            var company = (fvi.CompanyName ?? string.Empty).Trim();
            var product = (fvi.ProductName ?? string.Empty).Trim();
            var description = (fvi.FileDescription ?? string.Empty).Trim();
            var origName = (fvi.OriginalFilename ?? string.Empty).Trim();
            var signer = string.Empty;

            if (includeAuthenticode && !IsLikelyWindowsSystemBinary(imagePath, company))
                signer = TryGetAuthenticodeSignerSubject(imagePath);

            var meta = new BinaryMetadata(company, product, description, origName, signer);
            if (Cache.Count >= MaxCacheEntries)
                Cache.Clear();
            Cache[cacheKey] = meta;
            return meta;
        }
        catch
        {
            return null;
        }
    }

    public static bool IsSpecificOriginalFileName(string? originalFileName)
    {
        if (string.IsNullOrWhiteSpace(originalFileName))
            return false;

        var trimmed = Path.GetFileName(originalFileName.Trim());
        if (trimmed.Length < 5)
            return false;

        if (!trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            trimmed += ".exe";

        return !GenericFileNames.Contains(trimmed);
    }

    public static bool IsSpecificProductName(string? productName)
    {
        if (string.IsNullOrWhiteSpace(productName))
            return false;

        var trimmed = productName.Trim();
        return trimmed.Length >= 4 && !GenericProductNames.Contains(trimmed);
    }

    /// <summary>
    /// Reads the embedded Authenticode signer certificate Subject directly via Win32 crypt32.dll
    /// without network CRL/OCSP checks or deprecated APIs.
    /// </summary>
    public static string TryGetAuthenticodeSignerSubject(string filePath)
    {
        nint hStore = 0;
        nint hMsg = 0;
        nint pSignerInfo = 0;
        nint pCertCtx = 0;
        try
        {
            var ok = CryptQueryObject(
                CERT_QUERY_OBJECT_FILE,
                filePath,
                CERT_QUERY_CONTENT_FLAG_PKCS7_SIGNED_EMBEDDED,
                CERT_QUERY_FORMAT_FLAG_BINARY,
                0,
                out _,
                out _,
                out _,
                out hStore,
                out hMsg,
                0);

            if (!ok || hStore == 0 || hMsg == 0)
                return string.Empty;

            uint signerInfoSize = 0;
            if (!CryptMsgGetParam(hMsg, CMSG_SIGNER_INFO_PARAM, 0, 0, ref signerInfoSize) ||
                signerInfoSize == 0 ||
                signerInfoSize > 1024 * 1024)
                return string.Empty;

            pSignerInfo = Marshal.AllocHGlobal((int)signerInfoSize);
            if (!CryptMsgGetParam(hMsg, CMSG_SIGNER_INFO_PARAM, 0, pSignerInfo, ref signerInfoSize))
                return string.Empty;

            var signerInfo = Marshal.PtrToStructure<CMSG_SIGNER_INFO>(pSignerInfo);
            var lookupInfo = new CERT_INFO
            {
                Issuer = signerInfo.Issuer,
                SerialNumber = signerInfo.SerialNumber
            };

            pCertCtx = CertFindCertificateInStore(
                hStore,
                X509_ASN_ENCODING | PKCS_7_ASN_ENCODING,
                0,
                CERT_FIND_SUBJECT_CERT,
                ref lookupInfo,
                0);

            if (pCertCtx == 0)
                return string.Empty;

            using var cert = new X509Certificate2(pCertCtx);
            return cert.Subject ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
        finally
        {
            if (pCertCtx != 0) CertFreeCertificateContext(pCertCtx);
            if (pSignerInfo != 0) Marshal.FreeHGlobal(pSignerInfo);
            if (hStore != 0) CertCloseStore(hStore, 0);
            if (hMsg != 0) CryptMsgClose(hMsg);
        }
    }

    private static bool IsLikelyWindowsSystemBinary(string imagePath, string company)
    {
        if (!company.Equals("Microsoft Corporation", StringComparison.OrdinalIgnoreCase))
            return false;

        var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        return !string.IsNullOrEmpty(winDir) &&
               imagePath.StartsWith(winDir, StringComparison.OrdinalIgnoreCase);
    }

    private const uint CERT_QUERY_OBJECT_FILE = 1;
    private const uint CERT_QUERY_CONTENT_FLAG_PKCS7_SIGNED_EMBEDDED = 1 << 10;
    private const uint CERT_QUERY_FORMAT_FLAG_BINARY = 1 << 1;
    private const uint CMSG_SIGNER_INFO_PARAM = 6;
    private const uint X509_ASN_ENCODING = 0x00000001;
    private const uint PKCS_7_ASN_ENCODING = 0x00010000;
    private const uint CERT_FIND_SUBJECT_CERT = 11 << 16;

    [StructLayout(LayoutKind.Sequential)]
    private struct CRYPTOAPI_BLOB
    {
        public uint cbData;
        public nint pbData;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CRYPT_ALGORITHM_IDENTIFIER
    {
        public nint pszObjId;
        public CRYPTOAPI_BLOB Parameters;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CRYPT_BIT_BLOB
    {
        public uint cbData;
        public nint pbData;
        public uint cUnusedBits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CERT_PUBLIC_KEY_INFO
    {
        public CRYPT_ALGORITHM_IDENTIFIER Algorithm;
        public CRYPT_BIT_BLOB PublicKey;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CMSG_SIGNER_INFO
    {
        public uint dwVersion;
        public CRYPTOAPI_BLOB Issuer;
        public CRYPTOAPI_BLOB SerialNumber;
        public CRYPT_ALGORITHM_IDENTIFIER HashAlgorithm;
        public CRYPT_ALGORITHM_IDENTIFIER HashEncryptionAlgorithm;
        public CRYPTOAPI_BLOB EncryptedHash;
        public uint cAuthAttr;
        public nint rgAuthAttr;
        public uint cUnauthAttr;
        public nint rgUnauthAttr;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CERT_INFO
    {
        public uint dwVersion;
        public CRYPTOAPI_BLOB SerialNumber;
        public CRYPT_ALGORITHM_IDENTIFIER SignatureAlgorithm;
        public CRYPTOAPI_BLOB Issuer;
        public long NotBefore;
        public long NotAfter;
        public CRYPTOAPI_BLOB Subject;
        public CERT_PUBLIC_KEY_INFO SubjectPublicKeyInfo;
        public CRYPT_BIT_BLOB IssuerUniqueId;
        public CRYPT_BIT_BLOB SubjectUniqueId;
        public uint cExtension;
        public nint rgExtension;
    }

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CryptQueryObject(
        uint dwObjectType,
        [MarshalAs(UnmanagedType.LPWStr)] string pvObject,
        uint dwExpectedContentTypeFlags,
        uint dwExpectedFormatTypeFlags,
        uint dwFlags,
        out uint pdwMsgAndCertEncodingType,
        out uint pdwContentType,
        out uint pdwFormatType,
        out nint phCertStore,
        out nint phMsg,
        nint ppvContext);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptMsgGetParam(
        nint hCryptMsg,
        uint dwParamType,
        uint dwIndex,
        nint pvData,
        ref uint pcbData);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern nint CertFindCertificateInStore(
        nint hCertStore,
        uint dwCertEncodingType,
        uint dwFindFlags,
        uint dwFindType,
        ref CERT_INFO pvFindPara,
        nint pPrevCertContext);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CertFreeCertificateContext(nint pCertContext);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CertCloseStore(nint hCertStore, uint dwFlags);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptMsgClose(nint hCryptMsg);
}
