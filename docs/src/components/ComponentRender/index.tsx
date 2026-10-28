import React, {ReactNode} from 'react';
import ErrorBoundary from '@docusaurus/ErrorBoundary';
import CodeBlock from '@theme/CodeBlock';
import Tabs from '@theme/Tabs';
import TabItem from '@theme/TabItem';
import styles from './styles.module.css';

interface CodeFile {
  fileName: string;
  content: string;
}

interface ComponentRenderProps {
  children: ReactNode;
  /** One source text, or one entry per file, shown as tabs. */
  code: string | CodeFile[];
  language?: string;
  /** The source starts expanded unless this is false. */
  defaultOpen?: boolean;
}

/** Renders a live component above its collapsible F# source. */
export default function ComponentRender({
  children,
  code,
  language = 'fsharp',
  defaultOpen = true,
}: ComponentRenderProps) {
  return (
    <div className={styles.wrapper}>
      <div className={styles.preview}>
        <ErrorBoundary fallback={({error}) => <p>This demo crashed: {error.message}</p>}>
          {children}
        </ErrorBoundary>
      </div>
      <details open={defaultOpen}>
        <summary className={styles.summary}>Source</summary>
        {Array.isArray(code) ? (
          <Tabs>
            {code.map((file) => (
              <TabItem key={file.fileName} value={file.fileName} label={file.fileName}>
                <CodeBlock language={language} showLineNumbers>
                  {file.content}
                </CodeBlock>
              </TabItem>
            ))}
          </Tabs>
        ) : (
          <CodeBlock language={language} showLineNumbers>
            {code}
          </CodeBlock>
        )}
      </details>
    </div>
  );
}
