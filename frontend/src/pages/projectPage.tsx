import { useEffect, useState, useRef } from "react";
import "./projectPage.css"
import { useParams } from "react-router-dom"
import { runBasicApi } from "../helper";
import { type ProjectType } from '../projectType'

export function ProjectPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const [project, setProject] = useState<ProjectType>(); 
  const [selectedPdfId, setSelectedPdfId] = useState<string | null>(null);
  const [pdfIds, setPdfIds] = useState<string[]>([]);
  const [pdfUrl, setPdfUrl] = useState<string | null>(null);

  /*  
   Run get API -> return package,json under .GuitarConversion/{projectId}
   Run another get API -> return array of pdf ids of page's project 
   */
  useEffect(() => {
    const runEffect = async () => {
      const resBasicApi = await runBasicApi(`/api/getProject/${projectId}`, "GET");
      setProject(resBasicApi);

      const data = await runBasicApi(`/api/fileHandling/getPdfArray/${projectId}`, "GET");
      //if there is pdf files, set pdfIds state, otherwise do nothing 
    if (Array.isArray(data) && data.length > 0) {
      setPdfIds(data);
      setSelectedPdfId(data[0]); // triggers your existing pdfUrl effect
    }

    }
    runEffect();
  }, [])

  /*
    Run /api/{projectId}/{selectedPdfId} which returns a pdf file
    ingest pdf file onto UI
   */
  useEffect(() => {
    if (!selectedPdfId) return;

    // calling API 
    let objectUrl: string;
    const runEffect = async () => {
      const apiRes = await fetch(`/api/fileHandling/${projectId}/${selectedPdfId}`);
      const blob = await apiRes.blob();
      objectUrl = URL.createObjectURL(blob);
      setPdfUrl(objectUrl);
    }
    runEffect();

    // cleanup url to avoid memory leak 
    return () => {
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    }
  },[selectedPdfId]);
  
  /*
    input event handler
    upon running call API -> create a pdf file under .GuitarConversion/:projectId
  */
  const onFile = async (file: File | null) => {
    try {
      const form = new FormData();
      if (file) form.append('file', file);

      const apiRes = await fetch(`/api/fileHandling/${projectId}/newPdf`, {
        method: "POST",
        headers: {}, 
        body: form
      })

      if (!apiRes.ok) {
        const err = await apiRes.json().catch(() => ({}));
        throw new Error(err.error || err.hint || `HTTP ${apiRes.status}`);
      }

      const out = await apiRes.json();
      setSelectedPdfId(out.fileId);
    } catch (e) {
      console.log("error at projectPage.tsx onFile function, check it? ")
    }
  }

  const contentComponent = (
    <>
      <header className="topBar">
        <p>Guitar Conversion</p>
      </header>

      <main className="projectPage">
        <h1>{project?.name ?? "Loading..."}</h1>
        <p className="projectMeta">projectId = {project?.projectId}</p>
        
        {pdfIds ? (
          <div>
            {pdfIds.join("\n")}
          </div>  
        ): null}

        <section className="sheetSection">
          <h2>Music sheet</h2>

          <label className="uploadLabel">
            Upload PDF
            <input
              type="file"
              accept=".pdf"
              onChange={(e) => onFile(e.target.files?.[0] ?? null)}
            />
          </label>

          {pdfUrl ? (
            <iframe
              className="pdfFrame"
              src={pdfUrl}
              title="PDF viewer"
            />
          ) : (
            <div className="emptyPdf">No PDF yet — upload one above</div>
          )}
        </section>
      </main>
    </>
  )
  
  return contentComponent
}