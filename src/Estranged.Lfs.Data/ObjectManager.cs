using Estranged.Lfs.Data.Entities;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Estranged.Lfs.Data
{
    public class ObjectManager : IObjectManager
    {
        private readonly IBlobAdapter blobAdapter;

        public ObjectManager(IBlobAdapter blobAdapter)
        {
            this.blobAdapter = blobAdapter;
        }

        // toxic-lfs: objects are stored at <project>/<oid>. The adapter adds its own fixed KeyPrefix (if any) in front.
        private static void EnsureValidProject(string project)
        {
            if (!LfsProject.IsValid(project))
            {
                throw new System.ArgumentException($"Invalid project name; it must match {LfsProject.Pattern}.", nameof(project));
            }
        }

        private static SignedBlob InvalidOid() => new SignedBlob { ErrorCode = 422, ErrorMessage = "Invalid object ID; it must be a SHA-256 hex string." };

        public async Task<IEnumerable<ResponseObject>> UploadObjects(string project, IList<RequestObject> objects, CancellationToken token)
        {
            EnsureValidProject(project);

            IEnumerable<Task<SignedBlob>> uploadUriTasks = objects.Select(ob => LfsProject.IsValidOid(ob.Oid)
                ? blobAdapter.UriForUpload(LfsProject.ObjectKey(project, ob.Oid), ob.Size, token)
                : Task.FromResult(InvalidOid()));

            SignedBlob[] signedBlobs = await Task.WhenAll(uploadUriTasks).ConfigureAwait(false);

            return objects.Select((ob, index) => signedBlobs[index].ErrorCode.HasValue ? new ResponseObject
            {
                Oid = ob.Oid,
                Size = ob.Size,
                Error = new ResponseObjectError
                {
                    Code = signedBlobs[index].ErrorCode.Value,
                    Message = signedBlobs[index].ErrorMessage
                }
            } : new ResponseObject
            {
                Oid = ob.Oid,
                Size = ob.Size,
                Authenticated = true,
                Actions = new Actions
                {
                    Upload = new Action
                    {
                        Href = signedBlobs[index].Uri,
                        ExpiresIn = (long)signedBlobs[index].Expiry.TotalSeconds,
                        Headers = signedBlobs[index].Headers
                    }
                }
            });
        }

        public async Task<IEnumerable<ResponseObject>> DownloadObjects(string project, IList<RequestObject> objects, CancellationToken token)
        {
            EnsureValidProject(project);

            var responseObjects = new List<ResponseObject>();
            foreach ((RequestObject requestObject, Task<SignedBlob> signedBlobTask) in objects.Select(x => (x, LfsProject.IsValidOid(x.Oid)
                ? blobAdapter.UriForDownload(LfsProject.ObjectKey(project, x.Oid), token)
                : Task.FromResult(InvalidOid()))))
            {
                var signedBlob = await signedBlobTask.ConfigureAwait(false);

                if (signedBlob.ErrorCode.HasValue)
                {
                    responseObjects.Add(new ResponseObject
                    {
                        Oid = requestObject.Oid,
                        Size = requestObject.Size,
                        Error = new ResponseObjectError
                        {
                            Code = signedBlob.ErrorCode.Value,
                            Message = signedBlob.ErrorMessage
                        }
                    });
                }
                else
                {
                    responseObjects.Add(new ResponseObject
                    {
                        Oid = requestObject.Oid,
                        Size = signedBlob.Size.Value,
                        Authenticated = true,
                        Actions = new Actions
                        {
                            Download = new Action
                            {
                                Href = signedBlob.Uri,
                                ExpiresIn = (long)signedBlob.Expiry.TotalSeconds,
                                Headers = signedBlob.Headers
                            }
                        }
                    });
                }
            }

            return responseObjects;
        }
    }
}
